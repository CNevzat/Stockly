using Microsoft.EntityFrameworkCore;
using Stockly.Application;
using Stockly.Domain;
namespace Stockly.Infrastructure;

public sealed partial class SqliteProductStore(string databasePath) : IInventoryStore, IInventoryFiles, IProductWorkspace
{
    private InventoryDbContext CreateContext() => new(new DbContextOptionsBuilder<InventoryDbContext>()
        .UseSqlite(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString()).Options);

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        await using var db = CreateContext();
        await db.Database.MigrateAsync(cancellationToken);
    }
    public async Task<IReadOnlyList<Product>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var db = CreateContext();
        return await db.Products.AsNoTracking().OrderBy(x => x.Name).ToListAsync(cancellationToken);
    }
    public async Task AddAsync(Product product, CancellationToken cancellationToken = default)
    {
        await using var db = CreateContext();
        db.Products.Add(product);
        await db.SaveChangesAsync(cancellationToken);
    }
}

