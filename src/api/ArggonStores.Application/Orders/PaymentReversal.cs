namespace ArggonStores.Application.Orders;

/// <summary>
/// #749: a MercadoPago notification that reverses (or disputes) money on an order that was
/// already paid. Refunded and ChargedBack move a Paid order to Refunded and restore its
/// stock once; InMediation and PartialRefund only flag the order for the Manager.
/// </summary>
public enum PaymentReversal
{
    Refunded,
    ChargedBack,
    InMediation,
    PartialRefund
}
