namespace Stockly.Domain;

public sealed class Product
{
    private Product() { }
    public Guid Id { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string? Note { get; private set; }

    public Guid? CategoryId { get; private set; }
    public DateTime? CreatedUtc { get; private set; }
    public bool IsArchived { get; private set; }

    public void Update(string name, string? note, Guid? categoryId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Trim().Length > 200) throw new ArgumentException("Ürün adı en fazla 200 karakter olabilir.", nameof(name));
        Name = name.Trim();
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        CategoryId = categoryId;
    }
    public void SetArchived(bool archived) => IsArchived = archived;

    public static Product CreateImported(string name, string? note, string code)
    {
        var product = Create(name, note);
        if (!string.IsNullOrWhiteSpace(code))
        {
            if (code.Trim().Length > 100) throw new ArgumentException("Ürün kodu en fazla 100 karakter olabilir.");
            product.Code = code.Trim().ToUpperInvariant();
        }
        return product;
    }
    public static Product Create(string name, string? note = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Trim().Length > 200) throw new ArgumentException("Ürün adı en fazla 200 karakter olabilir.", nameof(name));
        var id = Guid.NewGuid();
        return new Product { CreatedUtc = DateTime.UtcNow, Id = id, Code = $"STK-{id:N}".ToUpperInvariant(), Name = name.Trim(), Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim() };
    }
}

