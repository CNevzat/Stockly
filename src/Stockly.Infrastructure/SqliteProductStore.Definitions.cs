using Microsoft.EntityFrameworkCore;
using Stockly.Domain;
namespace Stockly.Infrastructure;

public sealed partial class SqliteProductStore
{
    private static string RequireTreeName(string name)
    {
        name = RequireName(name);
        if (name.Contains('/')) throw new ArgumentException("Kategori ve konum adında / kullanılamaz; bu işaret hiyerarşi ayırıcısıdır.");
        return name;
    }
    private static void ValidateParent(Guid id, Guid? parentId, IReadOnlyDictionary<Guid, Guid?> parents)
    {
        var visited = new HashSet<Guid> { id };
        while (parentId.HasValue)
        {
            if (!visited.Add(parentId.Value)) throw new ArgumentException("Bir öğe kendi altına veya alt öğelerinden birinin altına taşınamaz.");
            if (!parents.TryGetValue(parentId.Value, out parentId)) throw new ArgumentException("Üst öğe bulunamadı.");
        }
    }
    public async Task UpdateCategoryAsync(Guid id, string name, Guid? parentId, CancellationToken ct = default)
    {
        name = RequireTreeName(name);
        await using var db = CreateContext(); await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var all = await db.Categories.ToListAsync(ct); var item = all.Single(x => x.Id == id);
        ValidateParent(id, parentId, all.ToDictionary(x => x.Id, x => x.ParentId));
        if (all.Any(x => x.Id != id && x.ParentId == parentId && Normalize(x.Name) == Normalize(name))) throw new ArgumentException("Bu düzeyde aynı adlı kategori var.");
        item.Name = name; item.ParentId = parentId; await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }
    public async Task DeleteCategoryAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = CreateContext(); await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.Categories.AnyAsync(x => x.ParentId == id, ct) || await db.Products.AnyAsync(x => x.CategoryId == id, ct)) throw new ArgumentException("Önce bu kategorinin ürünlerini ve alt kategorilerini taşıyın.");
        db.Categories.Remove(await db.Categories.SingleAsync(x => x.Id == id, ct)); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }
    public async Task UpdateLocationAsync(Guid id, string name, Guid? parentId, CancellationToken ct = default)
    {
        name = RequireTreeName(name);
        if (id == Location.UnspecifiedId || parentId == Location.UnspecifiedId) throw new ArgumentException("Belirtilmemiş konum değiştirilemez veya üst konum olarak kullanılamaz.");
        await using var db = CreateContext(); await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var all = await db.Locations.ToListAsync(ct); var item = all.Single(x => x.Id == id);
        ValidateParent(id, parentId, all.ToDictionary(x => x.Id, x => x.ParentId));
        if (all.Any(x => x.Id != id && x.ParentId == parentId && Normalize(x.Name) == Normalize(name))) throw new ArgumentException("Bu düzeyde aynı adlı konum var.");
        item.Name = name; item.ParentId = parentId; await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }
    public async Task DeleteLocationAsync(Guid id, CancellationToken ct = default)
    {
        if (id == Location.UnspecifiedId) throw new ArgumentException("Belirtilmemiş konum silinemez.");
        await using var db = CreateContext(); await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.Locations.AnyAsync(x => x.ParentId == id, ct) || await db.Balances.AnyAsync(x => x.LocationId == id && x.Quantity > 0, ct)) throw new ArgumentException("Önce konumdaki ürünleri ve alt konumları taşıyın.");
        if (await db.Movements.AnyAsync(x => x.LocationId == id || x.DestinationId == id, ct)) throw new ArgumentException("İşlem geçmişinde kullanılan konum silinemez; adını veya üst konumunu düzenleyebilirsiniz.");
        await db.Balances.Where(x => x.LocationId == id).ExecuteDeleteAsync(ct);
        db.Locations.Remove(await db.Locations.SingleAsync(x => x.Id == id, ct)); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }
    public async Task RenameAttributeAsync(Guid id, string name, CancellationToken ct = default)
    {
        name = RequireName(name); var normalized = Normalize(name);
        await using var db = CreateContext();
        if (await db.Attributes.AnyAsync(x => x.Id != id && x.NormalizedName == normalized, ct)) throw new ArgumentException("Bu nitelik adı zaten var.");
        var item = await db.Attributes.SingleAsync(x => x.Id == id, ct); item.Name = name; item.NormalizedName = normalized; await db.SaveChangesAsync(ct);
    }
    public async Task DeleteAttributeAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = CreateContext(); await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.ProductAttributes.AnyAsync(x => x.AttributeId == id, ct)) throw new ArgumentException("Önce niteliğin ürün bağlantılarını kaldırın.");
        await db.CategoryAttributes.Where(x => x.AttributeId == id).ExecuteDeleteAsync(ct);
        db.Attributes.Remove(await db.Attributes.SingleAsync(x => x.Id == id, ct)); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }
    public async Task RemoveTemplateAsync(Guid categoryId, Guid attributeId, CancellationToken ct = default)
    {
        await using var db = CreateContext();
        await db.CategoryAttributes.Where(x => x.CategoryId == categoryId && x.AttributeId == attributeId).ExecuteDeleteAsync(ct);
    }
    public async Task RemoveProductAttributeAsync(Guid productId, Guid attributeId, CancellationToken ct = default)
    {
        await using var db = CreateContext(); await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.Products.AnyAsync(x => x.Id == productId && x.IsArchived, ct)) throw new ArgumentException("Önce ürünü arşivden çıkarın.");
        await db.ProductAttributes.Where(x => x.ProductId == productId && x.AttributeId == attributeId).ExecuteDeleteAsync(ct); await transaction.CommitAsync(ct);
    }
}
