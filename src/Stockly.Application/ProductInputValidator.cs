using FluentValidation;
namespace Stockly.Application;

public sealed record ProductInput(string Name, string? Note);
public sealed class ProductInputValidator : AbstractValidator<ProductInput>
{
    public ProductInputValidator()
    {
        RuleFor(x => x.Name).Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("Ürün adı zorunludur.");
        RuleFor(x => x.Name).Must(name => name is null || name.Trim().Length <= 200).WithMessage("Ürün adı en fazla 200 karakter olabilir.");
    }
}
