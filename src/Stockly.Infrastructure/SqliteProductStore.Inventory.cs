using System.Globalization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Stockly.Application;
using Stockly.Domain;
namespace Stockly.Infrastructure;

public sealed partial class SqliteProductStore
{
    private static string RequireName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200)
            throw new ArgumentException("Ad 1–200 karakter olmalıdır.");
        return name.Trim();
    }
    private static string Normalize(string name) => name.ToUpper(CultureInfo.GetCultureInfo("tr-TR"));

    public async Task<InventorySnapshot> GetSnapshotAsync(CancellationToken ct = default)
    {
        await using var db = CreateContext();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        return new(await db.Products.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct),
            await db.Categories.AsNoTracking().ToListAsync(ct), await db.Locations.AsNoTracking().ToListAsync(ct),
            await db.Attributes.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct),
            await db.CategoryAttributes.AsNoTracking().ToListAsync(ct), await db.ProductAttributes.AsNoTracking().ToListAsync(ct),
            await db.Balances.AsNoTracking().ToListAsync(ct), await db.Movements.AsNoTracking().OrderByDescending(x => x.CreatedUtc).ToListAsync(ct));
    }
    public async Task<Guid> CreateCategoryAsync(string name, Guid? parentId, CancellationToken ct = default)
    {
        name = RequireTreeName(name);
        await using var db = CreateContext();
        if (parentId.HasValue && !await db.Categories.AnyAsync(x => x.Id == parentId, ct)) throw new ArgumentException("Üst kategori bulunamadı.");
        var siblings = await db.Categories.Where(x => x.ParentId == parentId).ToListAsync(ct);
        if (siblings.Any(x => Normalize(x.Name) == Normalize(name))) throw new ArgumentException("Bu düzeyde aynı adlı kategori var.");
        var category = new Category { Name = name, ParentId = parentId };
        db.Categories.Add(category); await db.SaveChangesAsync(ct); return category.Id;
    }
    public async Task<Guid> CreateLocationAsync(string name, Guid? parentId, CancellationToken ct = default)
    {
        name = RequireTreeName(name);
        await using var db = CreateContext();
        if (parentId == Location.UnspecifiedId) throw new ArgumentException("Belirtilmemiş konumun altına konum eklenemez.");
        if (parentId.HasValue && !await db.Locations.AnyAsync(x => x.Id == parentId, ct)) throw new ArgumentException("Üst konum bulunamadı.");
        var siblings = await db.Locations.Where(x => x.ParentId == parentId).ToListAsync(ct);
        if (siblings.Any(x => Normalize(x.Name) == Normalize(name))) throw new ArgumentException("Bu düzeyde aynı adlı konum var.");
        var location = new Location { Name = name, ParentId = parentId };
        db.Locations.Add(location); await db.SaveChangesAsync(ct); return location.Id;
    }
    public async Task<Guid> CreateAttributeAsync(string name, CancellationToken ct = default)
    {
        name = RequireName(name);
        await using var db = CreateContext();
        var normalized = Normalize(name);
        var existing = await db.Attributes.SingleOrDefaultAsync(x => x.NormalizedName == normalized, ct);
        if (existing is not null) return existing.Id;
        var attribute = new AttributeDefinition { Name = name, NormalizedName = normalized };
        db.Attributes.Add(attribute); await db.SaveChangesAsync(ct); return attribute.Id;
    }
    public async Task SetTemplateAsync(Guid categoryId, Guid attributeId, CancellationToken ct = default)
    {
        await using var db = CreateContext();
        if (!await db.Categories.AnyAsync(x => x.Id == categoryId, ct) || !await db.Attributes.AnyAsync(x => x.Id == attributeId, ct))
            throw new ArgumentException("Kategori veya nitelik bulunamadı.");
        if (await db.CategoryAttributes.AnyAsync(x => x.CategoryId == categoryId && x.AttributeId == attributeId, ct)) return;
        db.CategoryAttributes.Add(new CategoryAttribute { CategoryId = categoryId, AttributeId = attributeId });
        await db.SaveChangesAsync(ct);
    }
    public async Task SaveProductAsync(Guid id, string name, string? note, Guid? categoryId, IReadOnlyDictionary<Guid, string> values, CancellationToken ct = default)
    {
        await new ProductInputValidator().ValidateAndThrowAsync(new ProductInput(name, note), ct);
        await using var db = CreateContext();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var product = id == Guid.Empty ? Product.Create(name, note) : await db.Products.SingleAsync(x => x.Id == id, ct);
        if (id == Guid.Empty) db.Products.Add(product);
        id = product.Id;
        if (product.IsArchived) throw new ArgumentException("Önce ürünü arşivden çıkarın.");
        if (categoryId.HasValue && !await db.Categories.AnyAsync(x => x.Id == categoryId, ct)) throw new ArgumentException("Kategori bulunamadı.");
        var known = await db.Attributes.Select(x => x.Id).ToListAsync(ct);
        if (values.Keys.Any(x => !known.Contains(x))) throw new ArgumentException("Nitelik bulunamadı.");
        product.Update(name, note, categoryId);
        // Only supplied attributes are changed; category changes never erase existing values.
        foreach (var (attributeId, value) in values)
        {
            var entry = await db.ProductAttributes.FindAsync([id, attributeId], ct);
            if (entry is null) db.ProductAttributes.Add(new ProductAttribute { ProductId = id, AttributeId = attributeId, Value = value.Trim() });
            else entry.Value = value.Trim();
        }
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }
    public async Task MoveStockAsync(Guid productId, StockOperation operation, Guid locationId, Guid? destinationId, int quantity, string? note, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(operation)) throw new ArgumentException("Geçersiz işlem.");
        if (quantity < 0 || (operation != StockOperation.Count && quantity == 0)) throw new ArgumentException("İşlem adedi pozitif olmalıdır; sayım sıfır olabilir.");
        if (operation == StockOperation.Transfer && (!destinationId.HasValue || destinationId == locationId)) throw new ArgumentException("Farklı bir hedef konum seçin.");
        await using var db = CreateContext();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var product = await db.Products.SingleAsync(x => x.Id == productId, ct);
        if (product.IsArchived) throw new ArgumentException("Arşivdeki ürünün stoğu değiştirilemez.");
        if (!await db.Locations.AnyAsync(x => x.Id == locationId, ct)) throw new ArgumentException("Konum bulunamadı.");
        var balance = await db.Balances.FindAsync([productId, locationId], ct);
        var previous = balance?.Quantity ?? 0;
        var result = operation switch
        {
            StockOperation.Add => checked(previous + quantity),
            StockOperation.Remove or StockOperation.Transfer => previous - quantity,
            StockOperation.Count => quantity,
            _ => throw new ArgumentException("Geçersiz işlem.")
        };
        if (result < 0) throw new ArgumentException("Bu konumda yeterli adet yok.");
        if (balance is null) { balance = new StockBalance { ProductId = productId, LocationId = locationId }; db.Balances.Add(balance); }
        balance.Quantity = result;
        if (operation == StockOperation.Transfer)
        {
            if (!await db.Locations.AnyAsync(x => x.Id == destinationId, ct)) throw new ArgumentException("Hedef konum bulunamadı.");
            var target = await db.Balances.FindAsync([productId, destinationId!.Value], ct);
            if (target is null) { target = new StockBalance { ProductId = productId, LocationId = destinationId.Value }; db.Balances.Add(target); }
            target.Quantity = checked(target.Quantity + quantity);
        }
        db.Movements.Add(new StockMovement
        {
            ProductId = productId,
            LocationId = locationId,
            DestinationId = operation == StockOperation.Transfer ? destinationId : null,
            Operation = operation,
            Quantity = quantity,
            PreviousQuantity = previous,
            ResultQuantity = result,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()
        });
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }
    public async Task SetArchivedAsync(Guid productId, bool archived, CancellationToken ct = default)
    {
        await using var db = CreateContext();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var product = await db.Products.SingleAsync(x => x.Id == productId, ct);
        if (archived && await db.Balances.AnyAsync(x => x.ProductId == productId && x.Quantity > 0, ct)) throw new ArgumentException("Yalnızca toplam adedi sıfır olan ürün arşivlenebilir.");
        product.SetArchived(archived); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }
    public async Task DeleteProductAsync(Guid productId, CancellationToken ct = default)
    {
        await using var db = CreateContext();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var product = await db.Products.SingleAsync(x => x.Id == productId, ct);
        if (!product.IsArchived || await db.Balances.AnyAsync(x => x.ProductId == productId && x.Quantity > 0, ct))
            throw new ArgumentException("Kalıcı silme için ürün arşivde ve sıfır adette olmalıdır.");
        db.Products.Remove(product); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }
}
