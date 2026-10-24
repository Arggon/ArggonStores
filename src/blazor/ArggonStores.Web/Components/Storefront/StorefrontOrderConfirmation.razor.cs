using Microsoft.AspNetCore.Components;
using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Components.Storefront;

public partial class StorefrontOrderConfirmation : ComponentBase
{
    [Parameter] public PublicStoreDto? Store { get; set; }
    [Parameter] public EcommerceOrderDto? OrderConfirmation { get; set; }
    [Parameter] public bool ReturningFromPayment { get; set; }
    [Parameter] public string? PaymentReturnStatus { get; set; }
    [Parameter] public string? CheckoutError { get; set; }
    [Parameter] public bool IsRedirecting { get; set; }
    [Parameter] public EventCallback OnPayNow { get; set; }
    [Parameter] public EventCallback OnCreateAnother { get; set; }

    /// <summary>
    /// "Pagar ahora" is offered only while the order's payment is pending AND the
    /// store has MercadoPago enabled (spec store-commerce-capabilities-140) AND the
    /// order is not a cash pickup order (task-pickup-cash-payment — cash orders
    /// have no MercadoPago transaction to pay into, ever). A store payload without
    /// the flag (or no payload at all) keeps the button — fail open at the UI; the
    /// payment-preference endpoint fails closed anyway.
    /// </summary>
    public bool ShowsPayNow =>
        (OrderConfirmation?.PaymentStatus?.ToLowerInvariant() == "pending" || IsRetryableFailedPayment)
        && OrderConfirmation?.PaymentInReview != true
        && !IsCashOrder
        && (Store?.MercadoPagoEnabled ?? true);

    /// <summary>The created order is collected in cash at the store counter
    /// (task-pickup-cash-payment): the confirmation shows the efectivo copy
    /// instead of the MercadoPago flows. Only while freshly created and pending —
    /// a payment-return visit never happens for cash orders.</summary>
    public bool AwaitsCashAtPickup =>
        !ReturningFromPayment
        && OrderConfirmation?.PaymentStatus?.ToLowerInvariant() == "pending"
        && IsCashOrder;

    /// <summary>#885: a rejected or cancelled MercadoPago payment (order and payment
    /// both Failed) can be retried with "Pagar ahora"; the server enforces the retry
    /// window and never opens a preference for a paid order.</summary>
    private bool IsRetryableFailedPayment =>
        string.Equals(OrderConfirmation?.PaymentStatus, "Failed", StringComparison.OrdinalIgnoreCase)
        && string.Equals(OrderConfirmation?.Status, "Failed", StringComparison.OrdinalIgnoreCase);

    private bool IsCashOrder =>
        string.Equals(OrderConfirmation?.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the store's online payment is off and the order still
    /// awaits payment — the copy explains the pay-on-coordination path. Cash
    /// pickup orders have their own copy (task-pickup-cash-payment).</summary>
    /// <summary>#885: Mercado Pago is reviewing a payment; the retry is hidden and the
    /// confirmation explains why.</summary>
    public bool PaymentInReview => OrderConfirmation?.PaymentInReview == true && !IsCashOrder;

    public bool AwaitsCoordinatedPayment =>
        !PaymentInReview
        && !ShowsPayNow
        && !AwaitsCashAtPickup
        && OrderConfirmation is not null
        && OrderConfirmation.PaymentStatus?.ToLowerInvariant() == "pending";
}
