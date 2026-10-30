namespace ArggonStores.Application.Orders;

/// <summary>#748: per-store reconcile under an existing <c>RunAs(storeId)</c> scope.</summary>
public interface IMercadoPagoOrderReconciler
{
    /// <summary>
    /// Searches MP for PendingPayment Card orders in the age window and feeds approved
    /// payments through the shared verify + <see cref="IOrderService.UpdatePaymentStatusAsync"/> path.
    /// Caller must already be in <c>RunAs(storeId)</c>. Does not call <c>RunAsPlatform</c>.
    /// </summary>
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
