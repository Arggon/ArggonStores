namespace ArggonStores.Application.Billing;


public interface IBandEvaluationProcessor
{




    Task ProcessStoreAsync(
        Guid storeId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);
}
