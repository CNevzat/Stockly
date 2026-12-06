namespace Stockly.Domain;

public sealed class ProductImage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public byte[] Data { get; set; } = [];
    public byte[] Thumbnail { get; set; } = [];
    public bool IsCover { get; set; }
}
