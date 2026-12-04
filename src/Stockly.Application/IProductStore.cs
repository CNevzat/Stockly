using Stockly.Domain;
namespace Stockly.Application;

public interface IProductStore
{
    Task<IReadOnlyList<Product>> ListAsync(CancellationToken cancellationToken = default);
    Task AddAsync(Product product, CancellationToken cancellationToken = default);
}

