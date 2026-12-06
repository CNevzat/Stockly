using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Stockly.Application;
using Stockly.Desktop;
using Stockly.Domain;
using Stockly.Infrastructure;
using Xunit;
namespace Stockly.Tests;

public sealed class ProductWorkspaceTests : IAsyncLifetime
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "StocklyTests", Guid.NewGuid().ToString("N"));
    private SqliteProductStore store = null!;
    public async Task InitializeAsync() { store = new(Path.Combine(directory, "data.db")); await store.InitializeAsync(); }
    public Task DisposeAsync() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); return Task.CompletedTask; }
    private static ProductEdit Draft(params InitialStock[] stock) => new(Guid.Empty, "Pense", "Atölye", null,
        new Dictionary<string, string> { ["Cins"] = "Kargaburun" }, stock, []);
    [Fact]
    public async Task Previous_schema_backup_migrates_without_inventing_creation_dates()
    {
        var legacyPath = Path.Combine(directory, "legacy.db");
        var legacy = new SqliteProductStore(legacyPath);
        var id = Guid.NewGuid();
        await using (var db = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite($"Data Source={legacyPath};Pooling=False").Options))
        {
            await db.GetService<IMigrator>().MigrateAsync("20261203152837_InventoryCore");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Products (Id, Code, Name, Note, CategoryId, IsArchived) VALUES ({id}, {"LEGACY"}, {"Eski pense"}, NULL, NULL, 0)");
        }
        var backup = Path.Combine(directory, "legacy.stocklybackup"); await legacy.BackupAsync(backup);
        await store.RestoreAsync(backup);
        var product = Assert.Single((await store.GetSnapshotAsync()).Products); Assert.Equal("Eski pense", product.Name); Assert.Null(product.CreatedUtc);
        Assert.Empty(await store.ReadPhotosAsync(id));
        await store.SaveEditAsync(Draft() with { Id = id }); Assert.Equal("Pense", Assert.Single((await store.GetSnapshotAsync()).Products).Name);
    }
    [Fact]
    public async Task Invalid_location_rolls_back_product_attributes_and_all_quantities()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveEditAsync(Draft(new(Location.UnspecifiedId, 4), new(Guid.NewGuid(), 3))));
        var state = await store.GetSnapshotAsync();
        Assert.Empty(state.Products); Assert.Empty(state.Attributes); Assert.Empty(state.Values); Assert.Empty(state.Balances); Assert.Empty(state.Movements);
    }
    [Fact]
    public async Task One_product_has_separate_location_quantities_and_children_do_not_reassign_it()
    {
        var location = await store.CreateLocationAsync("Atölye", null);
        var category = await store.CreateCategoryAsync("Aletler", null);
        var id = await store.SaveEditAsync(Draft(new(location, 3), new(Location.UnspecifiedId, 7)) with { CategoryId = category });
        var zeroLocation = await store.CreateLocationAsync("Yedek raf", null);
        var zeroId = await store.SaveEditAsync(Draft(new InitialStock(zeroLocation, 0)) with { Name = "Boş kutu" });
        Assert.Equal(0, Assert.Single((await store.GetSnapshotAsync()).Balances, x => x.ProductId == zeroId).Quantity);
        await store.SetArchivedAsync(zeroId, true); await store.DeleteProductAsync(zeroId);
        var child = await store.CreateLocationAsync("Raf", location);
        await store.CreateCategoryAsync("Penseler", category);
        var state = await store.GetSnapshotAsync();
        Assert.Equal(category, Assert.Single(state.Products).CategoryId);
        Assert.NotNull(state.Products[0].CreatedUtc); Assert.Equal(10, state.Balances.Sum(x => x.Quantity));
        Assert.DoesNotContain(state.Balances, x => x.LocationId == child);
        await store.MoveStockAsync(id, StockOperation.Transfer, location, child, 2, "Rafa taşı");
        state = await store.GetSnapshotAsync(); Assert.Equal(10, state.Balances.Sum(x => x.Quantity));
        Assert.Equal(1, state.Balances.Single(x => x.LocationId == location).Quantity);
        Assert.Equal(2, state.Balances.Single(x => x.LocationId == child).Quantity);
    }
    [Fact]
    public async Task Attribute_value_is_required_and_removal_does_not_change_other_values()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveEditAsync(Draft() with { Attributes = new Dictionary<string, string> { ["Boyut"] = " " } }));
        Assert.Empty((await store.GetSnapshotAsync()).Attributes);
        var id = await store.SaveEditAsync(Draft());
        await store.SaveEditAsync(Draft() with { Id = id, Attributes = new Dictionary<string, string> { ["Ağırlık"] = "100" } });
        var state = await store.GetSnapshotAsync();
        var value = Assert.Single(state.Values); Assert.Equal("100", value.Value);
        Assert.Equal("Ağırlık", state.Attributes.Single(x => x.Id == value.AttributeId).Name);
    }
    [Fact]
    public async Task Multiple_photos_cover_and_deletions_survive_backup_restore()
    {
        var image = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=");
        var first = new ProductPhoto(Guid.NewGuid(), image, image, true);
        var second = new ProductPhoto(Guid.NewGuid(), image, image, false);
        var id = await store.SaveEditAsync(Draft() with { Photos = [first, second] });
        await store.SaveEditAsync(Draft() with { Id = id, Photos = [first with { IsCover = false }, second with { IsCover = true }] });
        var backup = Path.Combine(directory, "photos.stocklybackup"); await store.BackupAsync(backup);
        await store.SaveEditAsync(Draft() with { Id = id, Photos = [] }); Assert.Empty(await store.ReadPhotosAsync(id));
        await store.RestoreAsync(backup);
        var restored = await store.ReadPhotosAsync(id); Assert.Equal(2, restored.Count); Assert.Equal(second.Id, restored.Single(x => x.IsCover).Id);
        Assert.Equal(image, restored[0].Data);
        var covers = await store.ReadCoversAsync([id]); Assert.Equal(image, covers[id]);
        await store.SaveEditAsync(Draft() with { Id = id, Photos = [first] }); Assert.Single(await store.ReadPhotosAsync(id));
        await store.SetArchivedAsync(id, true); await store.DeleteProductAsync(id); Assert.Empty(await store.ReadPhotosAsync(id));
    }
    [Fact]
    public async Task Next_step_and_inline_attributes_do_not_persist_until_final_save()
    {
        var model = new MainWindowViewModel(store, store.InitializeAsync); await model.LoadCommand.ExecuteAsync(null);
        model.NewProductCommand.Execute(null); model.ProductName = "Pense";
        model.NewAttributeName = "Boyut"; await model.CreateAndAttachAttributeCommand.ExecuteAsync(null);
        Assert.Empty(model.ProductAttributes); Assert.Empty((await store.GetSnapshotAsync()).Attributes);
        model.NewAttributeValue = "100"; await model.CreateAndAttachAttributeCommand.ExecuteAsync(null);
        Assert.Single(model.ProductAttributes); Assert.Empty((await store.GetSnapshotAsync()).Attributes);
        model.NextProductStepCommand.Execute(null); Assert.True(model.IsStockStep); Assert.Empty((await store.GetSnapshotAsync()).Products);
        model.QuantityText = "5"; model.AddInitialStockCommand.Execute(null);
        await model.AddCommand.ExecuteAsync(null);
        var state = await store.GetSnapshotAsync(); Assert.Single(state.Products); Assert.Single(state.Values); Assert.Equal(5, Assert.Single(state.Balances).Quantity);
        Assert.True(model.ShowProductList); Assert.False(model.HasUnsavedChanges);
    }
    [Fact]
    public async Task Pagination_export_contains_all_filtered_products_not_only_visible_page()
    {
        for (var i = 0; i < 25; i++) await store.SaveEditAsync(Draft() with { Name = $"Alet {i:D2}" });
        var model = new MainWindowViewModel(store, store.InitializeAsync); await model.LoadCommand.ExecuteAsync(null);
        Assert.Equal(12, model.Products.Count); model.NextPageCommand.Execute(null); Assert.Equal(12, model.Products.Count);
        model.NextPageCommand.Execute(null); Assert.Single(model.Products); Assert.False(model.CanNextPage);
        var path = Path.Combine(directory, "all.csv"); model.ExportFormat = "csv"; model.ChooseFileAsync = (_, _) => Task.FromResult<string?>(path);
        await model.ExportCommand.ExecuteAsync(null); Assert.Equal(26, File.ReadAllLines(path).Length);
        model.MinimumQuantity = "1"; Assert.Empty(model.Products); model.ResetFiltersCommand.Execute(null); Assert.Equal(12, model.Products.Count);
    }
}
