using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;
using ArggonStores.Shared.Payment;

namespace ArggonStores.Web.Pages;

public partial class Storefront
{
    [Inject] private IStoreService StoreService { get; set; } = default!;
    [Inject] private IStorefrontService StorefrontService { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;
    [Parameter] public string Subdomain { get; set; } = string.Empty;

    private StorefrontCatalog? catalogRef;
    private PublicStoreDto? store;
    private bool isRedirecting, returningFromPayment;
    private string? checkoutError, paymentPreferenceUrl, paymentReturnOrderId, paymentReturnStatus;
    private EcommerceOrderDto? orderConfirmation;

    protected override async Task OnInitializedAsync()
    {
        var uri = NavigationManager.ToAbsoluteUri(NavigationManager.Uri);
        var query = uri.Query;
        if (query.Contains("orderId="))
        {
            var start = query.IndexOf("orderId=") + 8;
            var end = query.IndexOf("&", start);
            paymentReturnOrderId = end == -1 ? query.Substring(start) : query.Substring(start, end - start);
            paymentReturnOrderId = Uri.UnescapeDataString(paymentReturnOrderId);
        }
        if (query.Contains("paymentStatus="))
        {
            var start = query.IndexOf("paymentStatus=") + 14;
            var end = query.IndexOf("&", start);
            paymentReturnStatus = end == -1 ? query.Substring(start) : query.Substring(start, end - start);
            paymentReturnStatus = Uri.UnescapeDataString(paymentReturnStatus);
        }

        if (query.Contains("orderId=") && query.Contains("paymentStatus="))
        {
            returningFromPayment = true;
            try
            {
                if (Guid.TryParse(paymentReturnOrderId, out var orderId))
                {
                    var tokenKey = $"order_token_{orderId}";
                    var savedToken = await JSRuntime.InvokeAsync<string>("localStorage.getItem", tokenKey);
                    if (!string.IsNullOrEmpty(savedToken))
                    {
                        var orderResult = await StorefrontService.GetOrderStatusAsync(savedToken);
                        if (orderResult.Data != null)
                        {
                            orderConfirmation = orderResult.Data;
                            paymentReturnStatus = orderResult.Data.PaymentStatus?.ToLowerInvariant() ?? paymentReturnStatus;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching order status: {ex.Message}");
            }
        }

        var storeResult = await StoreService.GetPublicStoreAsync(Subdomain);
        if (storeResult.Data != null)
        {
            store = storeResult.Data;
        }
    }

    private async Task HandlePayNow()
    {
        if (orderConfirmation == null) return;
        checkoutError = null;
        isRedirecting = true;

        try
        {
            var token = orderConfirmation.OrderToken;
            var response = (PaymentPreferenceResponse)await StorefrontService.CreatePaymentPreferenceAsync(orderConfirmation.Id, token);
            paymentPreferenceUrl = response.InitPoint;

            if (!string.IsNullOrEmpty(paymentPreferenceUrl))
            {
                NavigationManager.NavigateTo(paymentPreferenceUrl, forceLoad: true);
            }
            else
            {
                checkoutError = "No se pudo obtener el link de pago.";
                isRedirecting = false;
            }
        }
        catch (Exception ex)
        {
            checkoutError = "Error inesperado al iniciar el pago.";
            Console.WriteLine($"Error starting payment: {ex.Message}");
            isRedirecting = false;
        }
    }

    private void ResetStore()
    {
        orderConfirmation = null;
        paymentPreferenceUrl = null;
        paymentReturnOrderId = null;
        paymentReturnStatus = null;
        returningFromPayment = false;
        checkoutError = null;
        catalogRef?.ClearCart();
        NavigationManager.NavigateTo(AppRoutes.MarketplaceStoreDetail(Subdomain), forceLoad: false);
    }

    public void Dispose() => catalogRef?.Dispose();
}
