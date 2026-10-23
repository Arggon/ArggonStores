namespace ArggonStores.Domain.Enums;

public enum EcommerceOrderStatus
{
    Draft = 0,
    PendingPayment = 1,
    Paid = 2,
    Cancelled = 3,
    Failed = 4,
    Fulfilled = 5,

    /// <summary>
    /// #759 schema / #749 policy: a Paid order fully refunded or charged back in
    /// MercadoPago. Appended with an explicit value; existing values are never renumbered
    /// (the column is stored as int).
    /// </summary>
    Refunded = 6
}
