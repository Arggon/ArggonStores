using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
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
    [Parameter] public EventCallback OnRefreshStatus { get; set; }
    [Parameter] public EventCallback OnCreateAnother { get; set; }

    private ElementReference _outcomeHeading;
    private bool _focusOutcomePending;

    /// <summary>
    /// First-time confirmation (not a payment return): offer Pagar ahora while
    /// pending, MP enabled, and not cash. After a payment return with pending/
    /// authorized, hide it — that is confirming/processing, not checkout (Designer
    /// P1 #887).
    /// </summary>
    public bool ShowsPayNow =>
        !ReturningFromPayment
        && OrderConfirmation?.PaymentStatus?.ToLowerInvariant() == "pending"
        && !IsCashOrder
        && (Store?.MercadoPagoEnabled ?? true);

    /// <summary>
    /// MP returned the shopper but the webhook has not marked Paid yet — show
    /// processing copy and Actualizar, never Pagar ahora.
    /// </summary>
    public bool IsConfirmingPayment =>
        ReturningFromPayment
        && !IsPaidReturn
        && !IsFailedReturn
        && !IsCancelledReturn;

    public bool ShowsRefresh => IsConfirmingPayment;

    public bool IsPaidReturn =>
        ReturningFromPayment
        && PaymentReturnStatus is "paid" or "success";

    public bool IsFailedReturn =>
        ReturningFromPayment
        && PaymentReturnStatus is "failed" or "failure";

    public bool IsCancelledReturn =>
        ReturningFromPayment
        && PaymentReturnStatus is "cancelled" or "canceled";

    public bool AwaitsCashAtPickup =>
        !ReturningFromPayment
        && OrderConfirmation?.PaymentStatus?.ToLowerInvariant() == "pending"
        && IsCashOrder;

    private bool IsCashOrder =>
        string.Equals(OrderConfirmation?.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase);

    public bool AwaitsCoordinatedPayment =>
        !ShowsPayNow
        && !AwaitsCashAtPickup
        && !ReturningFromPayment
        && OrderConfirmation is not null
        && OrderConfirmation.PaymentStatus?.ToLowerInvariant() == "pending";

    /// <summary>status for paid/pending/confirming; alert only for hard failure.</summary>
    public string OutcomeRole => IsFailedReturn ? "alert" : "status";

    protected override void OnParametersSet()
    {
        if (ReturningFromPayment || OrderConfirmation is not null)
        {
            _focusOutcomePending = true;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_focusOutcomePending)
        {
            return;
        }

        _focusOutcomePending = false;
        try
        {
            await _outcomeHeading.FocusAsync();
        }
        catch (Exception)
        {
            // bUnit / element-not-ready: leave focus where it was.
        }
    }
}
