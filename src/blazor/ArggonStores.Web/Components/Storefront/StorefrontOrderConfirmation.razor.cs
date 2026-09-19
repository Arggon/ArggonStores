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
    /// "Pagar Ahora" is offered only while the order's payment is pending AND the
    /// store has MercadoPago enabled (spec store-commerce-capabilities-140). A
    /// store payload without the flag (or no payload at all) keeps the button —
    /// fail open at the UI; the payment-preference endpoint fails closed anyway.
    /// </summary>
    public bool ShowsPayNow =>
        OrderConfirmation?.PaymentStatus?.ToLowerInvariant() == "pending"
        && (Store?.MercadoPagoEnabled ?? true);

    /// <summary>True when the store's online payment is off and the order still
    /// awaits payment — the copy explains the pay-on-coordination path.</summary>
    public bool AwaitsCoordinatedPayment =>
        !ShowsPayNow
        && OrderConfirmation is not null
        && OrderConfirmation.PaymentStatus?.ToLowerInvariant() == "pending";
}
