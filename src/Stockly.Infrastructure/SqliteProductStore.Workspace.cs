using Microsoft.EntityFrameworkCore;
using Stockly.Application;
using Stockly.Domain;
namespace Stockly.Infrastructure;

public sealed partial class SqliteProductStore
{
    public async Task<IReadOnlyList<ProductPhoto>> ReadPhotosAsync(Guid productId, bool thumbnailsOnly = false, CancellationToken ct = default)
    {
        await using var db = CreateContext();
        return await db.ProductImages.AsNoTracking().Where(x => x.ProductId == productId).OrderByDescending(x => x.IsCover).ThenBy(x => x.Id)
            .Select(x => new ProductPhoto(x.Id, thumbnailsOnly ? Array.Empty<byte>() : x.Data, x.Thumbnail, x.IsCover)).ToListAsync(ct);
    }
    public async Task<IReadOnlyDictionary<Guid, byte[]>> ReadCoversAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        await using var db = CreateContext();
        return await db.ProductImages.AsNoTracking().Where(x => ids.Contains(x.ProductId) && x.IsCover)
            .ToDictionaryAsync(x => x.ProductId, x => x.Thumbnail, ct);
    }
    public async Task<Guid> SaveEditAsync(ProductEdit edit, CancellationToken ct = default)
    {
        RequireName(edit.Name);
        if (edit.Attributes.Any(x => string.IsNullOrWhiteSpace(x.Key) || string.IsNullOrWhiteSpace(x.Value)))
            throw new ArgumentException("Her niteliğin adı ve değeri birlikte girilmelidir.");
        if (edit.Attributes.Keys.Select(x => Normalize(RequireName(x))).Distinct().Count() != edit.Attributes.Count)
            throw new ArgumentException("Aynı nitelik birden fazla eklenemez.");
        if (edit.Photos.Count > 8 || edit.Photos.Select(x => x.Id).Distinct().Count() != edit.Photos.Count ||
            (edit.Photos.Count > 0 && edit.Photos.Count(x => x.IsCover) != 1)) throw new ArgumentException("En fazla 8 fotoğraf ve bir kapak seçin.");
        if (edit.Photos.Any(x => x.Data.Length == 0 || x.Data.Length > 10 * 1024 * 1024 || x.Thumbnail.Length == 0))
            throw new ArgumentException("Fotoğraf boyutu geçersiz.");
        if (edit.InitialStock.Any(x => x.Quantity < 0) || edit.InitialStock.Select(x => x.LocationId).Distinct().Count() != edit.InitialStock.Count)
            throw new ArgumentException("Lokasyonlar tekrarlanmamalı, adetler sıfır veya pozitif tam sayı olmalıdır.");
        if (edit.Id != Guid.Empty && edit.InitialStock.Count > 0) throw new ArgumentException("Mevcut ürün için stok işlemlerini kullanın.");
        await using var db = CreateContext();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var product = edit.Id == Guid.Empty ? Product.Create(edit.Name, edit.Note) : await db.Products.SingleAsync(x => x.Id == edit.Id, ct);
        if (product.IsArchived) throw new ArgumentException("Önce ürünü arşivden çıkarın.");
        if (edit.CategoryId.HasValue && !await db.Categories.AnyAsync(x => x.Id == edit.CategoryId, ct)) throw new ArgumentException("Kategori bulunamadı.");
        var locationIds = await db.Locations.Select(x => x.Id).ToListAsync(ct);
        if (edit.InitialStock.Any(x => !locationIds.Contains(x.LocationId))) throw new ArgumentException("Lokasyon bulunamadı.");
        if (edit.Id == Guid.Empty) db.Products.Add(product);
        product.Update(edit.Name, edit.Note, edit.CategoryId);
        var oldValues = await db.ProductAttributes.Where(x => x.ProductId == product.Id).ToListAsync(ct);
        db.ProductAttributes.RemoveRange(oldValues);
        var definitions = await db.Attributes.ToListAsync(ct);
        foreach (var pair in edit.Attributes)
        {
            var name = RequireName(pair.Key); var normalized = Normalize(name);
            var definition = definitions.FirstOrDefault(x => x.NormalizedName == normalized);
            if (definition is null) { definition = new AttributeDefinition { Name = name, NormalizedName = normalized }; db.Attributes.Add(definition); definitions.Add(definition); }
            var existing = oldValues.FirstOrDefault(x => x.AttributeId == definition.Id);
            if (existing is not null) { db.Entry(existing).State = EntityState.Unchanged; existing.Value = pair.Value.Trim(); }
            else db.ProductAttributes.Add(new ProductAttribute { ProductId = product.Id, AttributeId = definition.Id, Value = pair.Value.Trim() });
        }
        foreach (var stock in edit.InitialStock)
        {
            db.Balances.Add(new StockBalance { ProductId = product.Id, LocationId = stock.LocationId, Quantity = stock.Quantity });
            if (stock.Quantity > 0) db.Movements.Add(new StockMovement { ProductId = product.Id, LocationId = stock.LocationId, Operation = StockOperation.Add, Quantity = stock.Quantity, ResultQuantity = stock.Quantity, Note = "Başlangıç adedi" });
        }
        var oldPhotos = await db.ProductImages.Where(x => x.ProductId == product.Id).ToListAsync(ct);
        db.ProductImages.RemoveRange(oldPhotos.Where(x => edit.Photos.All(p => p.Id != x.Id)));
        foreach (var photo in edit.Photos)
        {
            var entry = oldPhotos.FirstOrDefault(x => x.Id == photo.Id);
            if (entry is null) { entry = new ProductImage { Id = photo.Id, ProductId = product.Id }; db.ProductImages.Add(entry); }
            entry.Data = photo.Data; entry.Thumbnail = photo.Thumbnail; entry.IsCover = photo.IsCover;
        }
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return product.Id;
    }
}
