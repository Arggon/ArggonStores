namespace ArggonStores.Application.Retention;


public interface IOperationalPurgeProcessor
{





    Task ProcessStoreAsync(Guid storeId, DateTime nowUtc, CancellationToken cancellationToken = default);
}
