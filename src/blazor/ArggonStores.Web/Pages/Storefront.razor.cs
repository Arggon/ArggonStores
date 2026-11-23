using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;
using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Helpers;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Pages;








public partial class Storefront
{
    [Inject]
    private ILogger<Storefront> Logger { get; set; } = default!;

    [Inject]
    private IStorefrontService StorefrontService { get; set; } = default!;

    [Inject]
    private IStorefrontCartState CartState { get; set; } = default!;

    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;




    [Inject]
    private TimeProvider TimeProvider { get; set; } = default!;

    [Parameter]
    public string Subdomain { get; set; } = string.Empty;

    private PublicStoreDto? store;

    private bool isRedirecting = false;



    private bool returningFromPayment = false;

    private EcommerceOrderDto? orderConfirmation;
    private string? paymentPreferenceUrl;
    private string? checkoutError;

    private string? paymentReturnOrderId;
    private string? paymentReturnStatus;





    [SupplyParameterFromQuery(Name = "orderId")]
    public string? OrderIdQuery { get; set; }

    [SupplyParameterFromQuery(Name = "paymentStatus")]
    public string? PaymentStatusQuery { get; set; }




    private (string? OrderId, string? Status)? processedReturn;






    private string orderFlowSubdomain = string.Empty;



    protected override async Task OnParametersSetAsync()
    {




        if (Subdomain != orderFlowSubdomain)
        {
            orderFlowSubdomain = Subdomain;
            store = null;
            isRedirecting = false;
            returningFromPayment = false;
            orderConfirmation = null;
            paymentPreferenceUrl = null;
            checkoutError = null;
            paymentReturnOrderId = null;
            paymentReturnStatus = null;
            processedReturn = null;
        }

        if (OrderIdQuery is null)
        {








            if (PaymentStatusQuery is not null)
            {
                StripPaymentReturnParamsFromUrl();
                return;
            }



            if (orderConfirmation is null)
            {
                await TryRestorePaymentReceiptAsync();
            }

            return;
        }





        var paymentStatus =
            string.IsNullOrWhiteSpace(PaymentStatusQuery) ? null : PaymentStatusQuery;








        if (paymentStatus is null)
        {
            StripPaymentReturnParamsFromUrl();
            return;
        }





        if (processedReturn == (OrderIdQuery, paymentStatus))
        {
            return;
        }

        processedReturn = (OrderIdQuery, paymentStatus);
        paymentReturnOrderId = OrderIdQuery;
        paymentReturnStatus = paymentStatus;
        returningFromPayment = true;

        try
        {
            if (Guid.TryParse(paymentReturnOrderId, out var orderId))
            {
                var tokenKey = $"order_token_{orderId}";
                var storedToken = await JSRuntime.InvokeAsync<string>("localStorage.getItem", tokenKey);



                var savedToken = OrderTokenStorage.ExtractToken(storedToken);
                if (!string.IsNullOrEmpty(savedToken))
                {
                    var orderResult = await StorefrontService.GetOrderStatusAsync(savedToken);
                    if (orderResult.Data != null)
                    {



                        orderConfirmation = string.IsNullOrEmpty(orderResult.Data.OrderToken)
                            ? orderResult.Data with { OrderToken = savedToken }
                            : orderResult.Data;
                        paymentPreferenceUrl = null;




                        paymentReturnStatus = string.IsNullOrWhiteSpace(orderResult.Data.PaymentStatus)
                            ? null
                            : orderResult.Data.PaymentStatus.ToLowerInvariant();

                        await PersistPaymentReceiptAsync(orderId);




                        if (ShouldClearOrderToken(paymentReturnStatus))
                        {
                            await JSRuntime.InvokeVoidAsync("localStorage.removeItem", tokenKey);
                            await ClearPaymentReceiptAsync();
                        }
                    }
                    else
                    {




                        Logger.LogWarning(
                            "Payment return for order {OrderId} did not resolve an order for the saved token",
                            orderId);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error fetching order status");
        }




        StripPaymentReturnParamsFromUrl();
    }


    private void StripPaymentReturnParamsFromUrl() =>
        PaymentReturnUrl.StripFromNavigation(NavigationManager);




    private static bool ShouldClearOrderToken(string? paymentStatus)
    {
        if (string.IsNullOrWhiteSpace(paymentStatus))
        {
            return false;
        }

        var s = paymentStatus.Trim().ToLowerInvariant();
        return s is "failed" or "failure" or "refunded" or "cancelled" or "canceled";
    }




    private void HandleStoreLoaded(PublicStoreDto loadedStore)
    {
        store = loadedStore;
    }







    private async Task HandleOrderCreated(StorefrontCheckoutOrderCreated created)
    {
        orderConfirmation = created.Order;

        if (!string.IsNullOrEmpty(created.Order.OrderToken))
        {
            try
            {




                await JSRuntime.InvokeVoidAsync(
                    "localStorage.setItem",
                    $"order_token_{created.Order.Id}",
                    OrderTokenStorage.ToStorageValue(created.Order.OrderToken, TimeProvider.GetUtcNow()));
            }
            catch (JSException ex)
            {
                Logger.LogWarning(ex, "Error saving order token for order {OrderId}", created.Order.Id);
            }
        }

        checkoutError = created.PreferenceError;
        paymentPreferenceUrl = created.InitPoint;
    }

    private async Task HandlePayNow()
    {
        if (orderConfirmation == null) return;
        checkoutError = null;
        isRedirecting = true;

        try
        {


            if (string.IsNullOrEmpty(paymentPreferenceUrl))
            {
                var token = orderConfirmation.OrderToken;
                var response = await StorefrontService.CreatePaymentPreferenceAsync(orderConfirmation.Id, token);
                paymentPreferenceUrl = response.InitPoint;
            }

            if (!string.IsNullOrEmpty(paymentPreferenceUrl))
            {


                if (!PaymentRedirectValidator.IsAllowedInitPoint(paymentPreferenceUrl))
                {
                    checkoutError = "El link de pago recibido no es válido. Intentá nuevamente.";
                    Logger.LogWarning(
                        "Rejected payment redirect to non-allowlisted host for order {OrderId}",
                        orderConfirmation.Id);
                    isRedirecting = false;
                    return;
                }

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
            checkoutError = "No pudimos iniciar el pago. Intentá de nuevo; si el pedido ya venció, hacé un pedido nuevo.";
            Logger.LogWarning(ex, "Error starting payment for order {OrderId}", orderConfirmation.Id);
            isRedirecting = false;
        }
    }

    private async Task HandleRefreshPaymentStatus()
    {
        if (orderConfirmation is null || string.IsNullOrEmpty(orderConfirmation.OrderToken))
        {

            if (orderConfirmation is null)
            {
                return;
            }

            var tokenKey = $"order_token_{orderConfirmation.Id}";
            try
            {
                var stored = await JSRuntime.InvokeAsync<string>("localStorage.getItem", tokenKey);
                var token = OrderTokenStorage.ExtractToken(stored);
                if (string.IsNullOrEmpty(token))
                {
                    return;
                }

                orderConfirmation = orderConfirmation with { OrderToken = token };
            }
            catch (JSException)
            {
                return;
            }
        }

        try
        {
            var orderResult = await StorefrontService.GetOrderStatusAsync(orderConfirmation.OrderToken!);
            if (orderResult.Data is null)
            {
                return;
            }

            orderConfirmation = string.IsNullOrEmpty(orderResult.Data.OrderToken)
                ? orderResult.Data with { OrderToken = orderConfirmation.OrderToken }
                : orderResult.Data;
            paymentReturnStatus = string.IsNullOrWhiteSpace(orderResult.Data.PaymentStatus)
                ? null
                : orderResult.Data.PaymentStatus.ToLowerInvariant();
            returningFromPayment = true;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error refreshing order status for order {OrderId}", orderConfirmation.Id);
        }
    }

    private async Task PersistPaymentReceiptAsync(Guid orderId)
    {
        if (string.IsNullOrEmpty(Subdomain))
        {
            return;
        }

        try
        {
            await JSRuntime.InvokeVoidAsync(
                "sessionStorage.setItem",
                PaymentReturnUrl.ReceiptStorageKey(Subdomain),
                orderId.ToString());
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error saving payment receipt for order {OrderId}", orderId);
        }
    }

    private async Task ClearPaymentReceiptAsync()
    {
        if (string.IsNullOrEmpty(Subdomain))
        {
            return;
        }

        try
        {
            await JSRuntime.InvokeVoidAsync(
                "sessionStorage.removeItem",
                PaymentReturnUrl.ReceiptStorageKey(Subdomain));
        }
        catch (JSException)
        {

        }
    }

    private async Task TryRestorePaymentReceiptAsync()
    {
        if (string.IsNullOrEmpty(Subdomain))
        {
            return;
        }

        try
        {
            var raw = await JSRuntime.InvokeAsync<string>(
                "sessionStorage.getItem",
                PaymentReturnUrl.ReceiptStorageKey(Subdomain));
            if (!Guid.TryParse(raw, out var orderId))
            {
                return;
            }

            var tokenKey = $"order_token_{orderId}";
            var storedToken = await JSRuntime.InvokeAsync<string>("localStorage.getItem", tokenKey);
            var savedToken = OrderTokenStorage.ExtractToken(storedToken);
            if (string.IsNullOrEmpty(savedToken))
            {
                await ClearPaymentReceiptAsync();
                return;
            }

            var orderResult = await StorefrontService.GetOrderStatusAsync(savedToken);
            if (orderResult.Data is null)
            {
                await ClearPaymentReceiptAsync();
                return;
            }

            orderConfirmation = string.IsNullOrEmpty(orderResult.Data.OrderToken)
                ? orderResult.Data with { OrderToken = savedToken }
                : orderResult.Data;
            paymentReturnOrderId = orderId.ToString();
            paymentReturnStatus = string.IsNullOrWhiteSpace(orderResult.Data.PaymentStatus)
                ? null
                : orderResult.Data.PaymentStatus.ToLowerInvariant();
            returningFromPayment = true;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error restoring payment receipt for subdomain {Subdomain}", Subdomain);
        }
    }

    private async Task ResetStore()
    {
        orderConfirmation = null;
        paymentPreferenceUrl = null;
        paymentReturnOrderId = null;
        paymentReturnStatus = null;
        returningFromPayment = false;
        await ClearPaymentReceiptAsync();





        await CartState.ClearCart();
        NavigationManager.NavigateTo(AppRoutes.MarketplaceStore(Subdomain), forceLoad: false);
    }
}
