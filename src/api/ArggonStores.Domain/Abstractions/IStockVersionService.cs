namespace ArggonStores.Domain.Abstractions;

public interface IStockVersionService
{
    Task<string> GetAsync(Guid storeId, CancellationToken cancellationToken = default);
    Task BumpAsync(Guid storeId, CancellationToken cancellationToken = default);
}
