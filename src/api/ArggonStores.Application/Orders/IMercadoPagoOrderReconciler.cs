namespace ArggonStores.Application.Orders;


public interface IMercadoPagoOrderReconciler
{





    Task<MercadoPagoOrderReconcileStoreResult> ReconcileStoreAsync(
        Guid storeId,
        ReconcileOptions options,
        string correlationId,
        CancellationToken cancellationToken = default);
}

public sealed class MercadoPagoOrderReconcileStoreResult
{
    public int OrdersScanned { get; init; }
    public int Paid { get; init; }
    public int VerificationRejected { get; init; }
    public int MpErrors { get; init; }
    public int SkippedBudget { get; init; }
    public bool StoreSkippedAfterFailures { get; init; }
}
