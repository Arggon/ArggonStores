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

    private static string FormatMoney(decimal value) => $"${value:N2}";
}
