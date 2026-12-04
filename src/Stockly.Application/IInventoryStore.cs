using Stockly.Domain;
namespace Stockly.Application;

public sealed record InventorySnapshot(IReadOnlyList<Product> Products, IReadOnlyList<Category> Categories,
    IReadOnlyList<Location> Locations, IReadOnlyList<AttributeDefinition> Attributes,
    IReadOnlyList<CategoryAttribute> Templates, IReadOnlyList<ProductAttribute> Values,
    IReadOnlyList<StockBalance> Balances, IReadOnlyList<StockMovement> Movements);

public sealed record ImportRow(int Line, string Code, string Name, string Category, string Location, int Quantity, string? Note, IReadOnlyDictionary<string, string> Attributes);
public sealed record ImportPreview(IReadOnlyList<ImportRow> Rows, IReadOnlyList<string> Errors, IReadOnlyList<string> Additions);
public interface IInventoryFiles
{
    Task BackupAsync(string path, CancellationToken ct = default);
    Task RestoreAsync(string path, CancellationToken ct = default);
    Task ExportAsync(string path, IReadOnlyCollection<Guid> productIds, CancellationToken ct = default);
    Task WriteTemplateAsync(string path, CancellationToken ct = default);
    Task<ImportPreview> PreviewImportAsync(string path, CancellationToken ct = default);
    Task ImportAsync(IReadOnlyList<ImportRow> rows, CancellationToken ct = default);
}

public interface IInventoryStore : IProductStore
{
    Task UpdateCategoryAsync(Guid id, string name, Guid? parentId, CancellationToken ct = default);
    Task DeleteCategoryAsync(Guid id, CancellationToken ct = default);
    Task UpdateLocationAsync(Guid id, string name, Guid? parentId, CancellationToken ct = default);
    Task DeleteLocationAsync(Guid id, CancellationToken ct = default);
    Task RenameAttributeAsync(Guid id, string name, CancellationToken ct = default);
    Task DeleteAttributeAsync(Guid id, CancellationToken ct = default);
    Task RemoveTemplateAsync(Guid categoryId, Guid attributeId, CancellationToken ct = default);
    Task RemoveProductAttributeAsync(Guid productId, Guid attributeId, CancellationToken ct = default);
    Task<InventorySnapshot> GetSnapshotAsync(CancellationToken ct = default);
    Task<Guid> CreateCategoryAsync(string name, Guid? parentId, CancellationToken ct = default);
    Task<Guid> CreateLocationAsync(string name, Guid? parentId, CancellationToken ct = default);
    Task<Guid> CreateAttributeAsync(string name, CancellationToken ct = default);
    Task SetTemplateAsync(Guid categoryId, Guid attributeId, CancellationToken ct = default);
    Task SaveProductAsync(Guid id, string name, string? note, Guid? categoryId, IReadOnlyDictionary<Guid, string> values, CancellationToken ct = default);
    Task MoveStockAsync(Guid productId, StockOperation operation, Guid locationId, Guid? destinationId, int quantity, string? note, CancellationToken ct = default);
    Task SetArchivedAsync(Guid productId, bool archived, CancellationToken ct = default);
    Task DeleteProductAsync(Guid productId, CancellationToken ct = default);
}
