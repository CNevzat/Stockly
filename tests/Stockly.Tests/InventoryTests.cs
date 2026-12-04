using Stockly.Domain;
using Stockly.Infrastructure;
using Xunit;
namespace Stockly.Tests;

public sealed class InventoryTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_names_are_rejected(string name) => Assert.ThrowsAny<ArgumentException>(() => Product.Create(name));

    [Fact]
    public async Task Product_survives_reopening_database()
    {
        var directory = Path.Combine(Path.GetTempPath(), "StocklyTests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "test.db");
        try
        {
            var store = new SqliteProductStore(path);
            await store.InitializeAsync();
            var product = Product.Create("  Kargaburun  ", "  Atölye  ");
            await store.AddAsync(product);
            var reopened = new SqliteProductStore(path);
            await reopened.InitializeAsync();
            var saved = Assert.Single(await reopened.ListAsync());
            Assert.Equal(product.Id, saved.Id);
            Assert.Equal(product.Code, saved.Code);
            Assert.Equal("Kargaburun", saved.Name);
            Assert.Equal("Atölye", saved.Note);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}

