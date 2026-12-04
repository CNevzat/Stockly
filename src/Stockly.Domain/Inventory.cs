namespace Stockly.Domain;

public sealed class Category
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public Guid? ParentId { get; set; }
}
public sealed class Location
{
    public static readonly Guid UnspecifiedId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public Guid? ParentId { get; set; }
}
public sealed class AttributeDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
}
public sealed class CategoryAttribute
{
    public Guid CategoryId { get; set; }
    public Guid AttributeId { get; set; }
}
public sealed class ProductAttribute
{
    public Guid ProductId { get; set; }
    public Guid AttributeId { get; set; }
    public string Value { get; set; } = "";
}
public sealed class StockBalance
{
    public Guid ProductId { get; set; }
    public Guid LocationId { get; set; }
    public int Quantity { get; set; }
}
public enum StockOperation { Add, Remove, Transfer, Count }
public sealed class StockMovement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public Guid LocationId { get; set; }
    public Guid? DestinationId { get; set; }
    public StockOperation Operation { get; set; }
    public int Quantity { get; set; }
    public int PreviousQuantity { get; set; }
    public int ResultQuantity { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public string? Note { get; set; }
}
