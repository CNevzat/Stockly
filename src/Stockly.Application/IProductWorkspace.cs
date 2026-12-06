namespace Stockly.Application;

public sealed record InitialStock(Guid LocationId, int Quantity);
public sealed record ProductPhoto(Guid Id, byte[] Data, byte[] Thumbnail, bool IsCover);
public sealed record ProductEdit(Guid Id, string Name, string? Note, Guid? CategoryId,
    IReadOnlyDictionary<string, string> Attributes, IReadOnlyList<InitialStock> InitialStock,
    IReadOnlyList<ProductPhoto> Photos);
public interface IProductWorkspace
{
    Task<Guid> SaveEditAsync(ProductEdit edit, CancellationToken ct = default);
    Task<IReadOnlyList<ProductPhoto>> ReadPhotosAsync(Guid productId, bool thumbnailsOnly = false, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, byte[]>> ReadCoversAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
}
