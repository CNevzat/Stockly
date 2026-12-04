using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Stockly.Domain;
using Stockly.Infrastructure;
using Xunit;
namespace Stockly.Tests;

public sealed class StockWorkflowTests : IAsyncLifetime
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "StocklyTests", Guid.NewGuid().ToString("N"));
    private SqliteProductStore store = null!;
    private Product product = null!;
    public async Task InitializeAsync()
    {
        store = new SqliteProductStore(Path.Combine(directory, "inventory.db"));
        await store.InitializeAsync();
        product = Product.Create("Pense"); await store.AddAsync(product);
    }
    public Task DisposeAsync()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(directory, true); return Task.CompletedTask;
    }
    [Fact]
    public async Task Transfer_preserves_total_and_records_one_movement()
    {
        var target = await store.CreateLocationAsync("Dolap", null);
        await store.MoveStockAsync(product.Id, StockOperation.Add, Location.UnspecifiedId, null, 5, "İlk sayım");
        await store.MoveStockAsync(product.Id, StockOperation.Transfer, Location.UnspecifiedId, target, 2, "Yerleştirme");
        var state = await store.GetSnapshotAsync();
        Assert.Equal(5, state.Balances.Sum(x => x.Quantity));
        Assert.Equal(2, state.Balances.Single(x => x.LocationId == target).Quantity);
        Assert.Equal(2, state.Movements.Count);
    }
    [Fact]
    public async Task Insufficient_transfer_has_no_partial_effects()
    {
        var target = await store.CreateLocationAsync("Raf", null);
        await store.MoveStockAsync(product.Id, StockOperation.Add, Location.UnspecifiedId, null, 2, null);
        await Assert.ThrowsAsync<ArgumentException>(() => store.MoveStockAsync(product.Id, StockOperation.Transfer, Location.UnspecifiedId, target, 3, null));
        var state = await store.GetSnapshotAsync();
        Assert.Equal(2, Assert.Single(state.Balances).Quantity); Assert.Single(state.Movements);
    }
    [Fact]
    public async Task Invalid_destination_rolls_back_source()
    {
        await store.MoveStockAsync(product.Id, StockOperation.Add, Location.UnspecifiedId, null, 2, null);
        await Assert.ThrowsAsync<ArgumentException>(() => store.MoveStockAsync(product.Id, StockOperation.Transfer, Location.UnspecifiedId, Guid.NewGuid(), 1, null));
        var state = await store.GetSnapshotAsync(); Assert.Equal(2, Assert.Single(state.Balances).Quantity); Assert.Single(state.Movements);
    }
    [Fact]
    public async Task Category_change_preserves_existing_attribute_values()
    {
        var category = await store.CreateCategoryAsync("Alet", null);
        var attribute = await store.CreateAttributeAsync("Cins");
        await store.SaveProductAsync(product.Id, "Pense", null, category, new Dictionary<Guid, string> { [attribute] = "Kargaburun" });
        await store.SaveProductAsync(product.Id, "Pense", null, null, new Dictionary<Guid, string>());
        var state = await store.GetSnapshotAsync();
        Assert.Null(Assert.Single(state.Products).CategoryId); Assert.Equal("Kargaburun", Assert.Single(state.Values).Value);
    }
    [Fact]
    public async Task Archive_requires_zero_and_delete_removes_only_product_data()
    {
        var attribute = await store.CreateAttributeAsync("Malzeme");
        await store.SaveProductAsync(product.Id, "Pense", null, null, new Dictionary<Guid, string> { [attribute] = "Çelik" });
        await store.MoveStockAsync(product.Id, StockOperation.Add, Location.UnspecifiedId, null, 1, null);
        await Assert.ThrowsAsync<ArgumentException>(() => store.SetArchivedAsync(product.Id, true));
        await Assert.ThrowsAsync<ArgumentException>(() => store.DeleteProductAsync(product.Id));
        await store.MoveStockAsync(product.Id, StockOperation.Count, Location.UnspecifiedId, null, 0, "Kayıp");
        await store.SetArchivedAsync(product.Id, true);
        await Assert.ThrowsAsync<ArgumentException>(() => store.MoveStockAsync(product.Id, StockOperation.Add, Location.UnspecifiedId, null, 1, null));
        await store.DeleteProductAsync(product.Id);
        var state = await store.GetSnapshotAsync();
        Assert.Empty(state.Products); Assert.Empty(state.Values); Assert.Empty(state.Balances); Assert.Empty(state.Movements);
        Assert.Single(state.Attributes); Assert.Single(state.Locations);
    }
    [Fact]
    public async Task New_product_and_values_are_atomic()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveProductAsync(Guid.Empty, "Yeni", null, null, new Dictionary<Guid, string> { [Guid.NewGuid()] = "X" }));
        Assert.Single((await store.GetSnapshotAsync()).Products);
    }
    [Fact]
    public async Task Hierarchy_rejects_cycles_and_deleting_nonempty_categories()
    {
        var parent = await store.CreateCategoryAsync("Alet", null); var child = await store.CreateCategoryAsync("Pense", parent);
        await Assert.ThrowsAsync<ArgumentException>(() => store.UpdateCategoryAsync(parent, "Alet", child));
        await Assert.ThrowsAsync<ArgumentException>(() => store.DeleteCategoryAsync(parent));
        await store.SaveProductAsync(product.Id, "Pense", null, child, new Dictionary<Guid, string>());
        await Assert.ThrowsAsync<ArgumentException>(() => store.DeleteCategoryAsync(child));
        Assert.Equal(parent, (await store.GetSnapshotAsync()).Categories.Single(x => x.Id == child).ParentId);
    }
    [Fact]
    public async Task Migration_preserves_initial_products()
    {
        var path = Path.Combine(directory, "old.db");
        var options = new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite($"Data Source={path}").Options;
        await using (var db = new InventoryDbContext(options))
        {
            var migrator = db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
            await migrator.MigrateAsync("20261203152213_InitialProducts");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Products (Id, Code, Name, Note) VALUES ({Guid.NewGuid()}, {"OLD-001"}, {"Eski ürün"}, {"Not"})");
        }
        var upgraded = new SqliteProductStore(path); await upgraded.InitializeAsync();
        var state = await upgraded.GetSnapshotAsync(); Assert.Equal("Eski ürün", Assert.Single(state.Products).Name); Assert.Single(state.Locations);
    }
}
