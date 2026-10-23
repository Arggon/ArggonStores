namespace ArggonStores.Domain.Enums;

/// <summary>
/// Why a stock movement was written (#759). Stored as int, values never renumbered.
/// <see cref="OrderStockRestore"/> is the one-per-order-and-product restore of a paid
/// order's stock (cancel of a Paid order today, refund/chargeback in #749), backstopped
/// by a partial unique index on (EcommerceOrderId, ProductId, Reason).
/// </summary>
public enum StockMovementReason
{
    Unspecified = 0,
    OrderStockRestore = 1
}
