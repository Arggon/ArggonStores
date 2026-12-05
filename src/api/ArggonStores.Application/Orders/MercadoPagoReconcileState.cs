namespace ArggonStores.Application.Orders;

public sealed record MercadoPagoReconcileState(DateTime? LastOkAtUtc, DateTime? LastErrorAtUtc, int DriftSweeps);
