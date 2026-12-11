namespace ArggonStores.Application.Orders;

public interface IMercadoPagoReconcileStateStore
{
    Task RecordOkAsync(DateTime finishedAtUtc, bool madeNoProgress, CancellationToken cancellationToken);

    Task RecordErrorAsync(DateTime finishedAtUtc, CancellationToken cancellationToken);

    Task<MercadoPagoReconcileState> ReadAsync(CancellationToken cancellationToken);

    Task<DateTime?> LastDoubleChargeRaisedAtAsync(CancellationToken cancellationToken);
}
