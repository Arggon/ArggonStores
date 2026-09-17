namespace ArggonStores.Domain.Abstractions;

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default);

    /// <summary>
    /// Detaches every tracked entity after a failed, rolled-back transaction so
    /// a retry attempt starts from a clean change tracker (e.g. receipt-number
    /// collision retries in SaleService).
    /// </summary>
    void ClearChangeTracker();
}
