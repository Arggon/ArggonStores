namespace ArggonStores.Domain.Enums;

/// <summary>
/// Why a stock movement was written (#759). Stored as int, values never renumbered.
/// <see cref="OrderStockRestore"/> is the one-per-order-and-product restore of a paid
/// order's stock (cancel of a Paid order today, refund/chargeback in #749), backstopped
/// by a partial unique index on (EcommerceOrderId, ProductId, Reason).
/// <see cref="OrderPartialStockRestore"/> is a merchant-picked restore when resolving a
/// PartialRefund attention item (#749 option B). Several are allowed per order/product;
/// <c>EcommerceOrderItem.QuantityRestored</c> is the double-restore guard.
/// </summary>
public enum StockMovementReason
{
    Unspecified = 0,
    OrderStockRestore = 1,
    OrderPartialStockRestore = 2
}
