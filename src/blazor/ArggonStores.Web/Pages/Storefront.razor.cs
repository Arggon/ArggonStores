using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;
using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Helpers;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Pages;

/// <summary>
/// Storefront orchestrator (spec inventory-component-decomposition-056): owns the
/// order-confirmation / payment-return flow and selects the view. The catalog
/// plane (search, filters, products, pagination, cart, checkout) lives in
/// <see cref="StorefrontCatalog"/>, which stays mounted with its view gated —
/// see the lifetime rationale on the page markup.
/// </summary>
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

    // Nullable inject (same convention as StorefrontCartAside.TimeProvider):
    // production DI registers TimeProvider.System (Program.cs) and tests may
    // substitute a FakeTimeProvider; unset it falls back to the system clock.
    [Inject]
    private TimeProvider TimeProvider { get; set; } = default!;

    [Parameter]
    public string Subdomain { get; set; } = string.Empty;

    private PublicStoreDto? store;

    private bool isRedirecting = false;
    // True while the payment-return state owns the view: either the resolved
    // confirmation (orderConfirmation set) or — when nothing resolved — the neutral
    // not-found guidance (bug-storefront-payment-return-fake-success).
    private bool returningFromPayment = false;

    private EcommerceOrderDto? orderConfirmation;
    private string? paymentPreferenceUrl;
    private string? checkoutError;

    private string? paymentReturnOrderId;
    private string? paymentReturnStatus;

    // Payment-return binding (design D3): the two return params are bound from the
    // query string, so SPA navigations to the storefront route carrying them update
    // the parameters too — OnParametersSetAsync then picks the return up, not just
    // the initial full-page load.
    [SupplyParameterFromQuery(Name = "orderId")]
    public string? OrderIdQuery { get; set; }

    [SupplyParameterFromQuery(Name = "paymentStatus")]
    public string? PaymentStatusQuery { get; set; }

    // Once-per-return guard: the exact (orderId, paymentStatus) pair that has been
    // processed already never re-triggers the flow (re-renders, our own replace
    // navigation below, refreshes of the cleaned URL all pass through here again).
    private (string? OrderId, string? Status)? processedReturn;

    // Subdomain the order-flow state belongs to (task-issue-7): the component
    // instance is reused across same-template SPA navigations, so a changed
    // Subdomain must reset the confirmation/return state here — the catalog resets
    // its own plane in its OnParametersSetAsync. The empty default makes the very
    // first parameter set run the reset as a no-op over untouched default fields.
    private string orderFlowSubdomain = string.Empty;

    // Payment-return processing (design D3): runs on every parameter set — the
    // initial load and every SPA navigation that changes the bound query params.
    protected override async Task OnParametersSetAsync()
    {
        // Subdomain change (task-issue-7): a navigation between the two storefront
        // routes is a new store visit — clear every order-flow field (including the
        // branding copy, mirroring the pre-extraction reload's reset) before any
        // fresh return processing below.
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
            // Orphan paymentStatus (mirrored bug-issue-66): a lone paymentStatus key
            // without an orderId was never a payment return either — the gateway
            // appends the pair together, so a status-only URL only shows up in
            // stale/shared/bookmarked URLs. No payment state is set (no confirmation,
            // no not-found guidance, no order lookup): the dirty param is just
            // stripped — whatever its value — so the URL stays clean and shareable.
            // The replace navigation below is same-page for the products load, so
            // the catalog's location handler skips it — no extra reload.
            if (PaymentStatusQuery is not null)
            {
                StripPaymentReturnParamsFromUrl();
                return;
            }

            // Designer P3 (#887): hard refresh of the cleaned URL — restore the last
            // payment-return confirmation from the non-secret receipt id + order token.
            if (orderConfirmation is null)
            {
                await TryRestorePaymentReceiptAsync();
            }

            return;
        }

        // A paymentStatus without a recognizable value behaves like an absent param:
        // `?orderId=X&paymentStatus=` is exactly the bug-issue-66 orphan-orderId URL
        // (the gateway never sends an empty status beside an id), so it takes the
        // same strip-without-processing path below.
        var paymentStatus =
            string.IsNullOrWhiteSpace(PaymentStatusQuery) ? null : PaymentStatusQuery;

        // Bug-issue-66 (orphan orderId): a lone ?orderId=X without paymentStatus was
        // never a payment return — the gateway appends the pair together, so an
        // unpaired orderId only shows up in stale/shared/bookmarked URLs captured
        // mid-redirect. No payment state is set (no confirmation banner, no order
        // lookup): the orphan param is just stripped so the URL stays clean and
        // shareable. The replace navigation below is same-page for the products
        // load, so the catalog's location handler skips it — no extra reload.
        if (paymentStatus is null)
        {
            StripPaymentReturnParamsFromUrl();
            return;
        }

        // Once-per-return guard: the exact (orderId, paymentStatus) pair that has
        // been processed already never re-triggers the flow (re-renders, our own
        // replace navigation below, refreshes of the cleaned URL all pass through
        // here again).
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
                // Envelope-aware read (task sweep-stale-guest-order-tokens-from-
                // localstorage): entries written after the sweep landed are JSON
                // envelopes {token, createdAt}; pre-sweep entries are the bare token.
                var savedToken = OrderTokenStorage.ExtractToken(storedToken);
                if (!string.IsNullOrEmpty(savedToken))
                {
                    var orderResult = await StorefrontService.GetOrderStatusAsync(savedToken);
                    if (orderResult.Data != null)
                    {
                        // #885 / Designer P3: keep guest token in memory for Actualizar
                        // / Pagar ahora when the status DTO omits OrderToken. Clear
                        // stale preference URL so retry creates a fresh one.
                        orderConfirmation = string.IsNullOrEmpty(orderResult.Data.OrderToken)
                            ? orderResult.Data with { OrderToken = savedToken }
                            : orderResult.Data;
                        paymentPreferenceUrl = null;
                        // Security P3 (#887): once the order is resolved, drive the
                        // banner only from the persisted PaymentStatus. Never fall
                        // back to the query's paymentStatus — a null/empty DB status
                        // means pending/unknown, not "paid because MP said so in the URL".
                        paymentReturnStatus = string.IsNullOrWhiteSpace(orderResult.Data.PaymentStatus)
                            ? null
                            : orderResult.Data.PaymentStatus.ToLowerInvariant();

                        await PersistPaymentReceiptAsync(orderId);

                        // Designer P3 (#887): keep the token on Paid so a hard refresh
                        // of the cleaned URL can re-fetch the confirmation. Clear only
                        // for failed/refunded/cancelled.
                        if (ShouldClearOrderToken(paymentReturnStatus))
                        {
                            await JSRuntime.InvokeVoidAsync("localStorage.removeItem", tokenKey);
                            await ClearPaymentReceiptAsync();
                        }
                    }
                    else
                    {
                        // Unresolvable return (bug-storefront-payment-return-fake-success):
                        // the saved token did not resolve an order. The page shows the
                        // neutral not-found view instead of fabricating a confirmation from
                        // the query-string status.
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

        // Strip the return params from the URL (keeping e.g. ?page) so a refresh or
        // re-initialization cannot re-process the payment return. The in-memory
        // display fields are kept so the confirmation stays visible.
        StripPaymentReturnParamsFromUrl();
    }

    // Shared with MyOrderDetail via PaymentReturnUrl (Security P3 #887 / #898).
    private void StripPaymentReturnParamsFromUrl() =>
        PaymentReturnUrl.StripFromNavigation(NavigationManager);

    // Designer P3 (#887): keep the order token on Paid/success so a hard refresh of
    // the cleaned URL can re-show the confirmation (with the session receipt id).
    // Still drop the token for failed/refunded/cancelled — no paid receipt to restore.
    private static bool ShouldClearOrderToken(string? paymentStatus)
    {
        if (string.IsNullOrWhiteSpace(paymentStatus))
        {
            return false;
        }

        var s = paymentStatus.Trim().ToLowerInvariant();
        return s is "failed" or "failure" or "refunded" or "cancelled" or "canceled";
    }

    // The catalog's background store load resolved the visit's branding; kept here
    // for the order-confirmation view (its currency symbol), which renders while
    // the catalog view does not.
    private void HandleStoreLoaded(PublicStoreDto loadedStore)
    {
        store = loadedStore;
    }

    /// <summary>
    /// Receives the order created by the StorefrontCheckout child component (via the
    /// catalog): stores the confirmation, persists the order token for the
    /// payment-return flow, and keeps the payment preference result (init_point or
    /// its error) for the confirmation screen's "Pagar ahora" action.
    /// </summary>
    private async Task HandleOrderCreated(StorefrontCheckoutOrderCreated created)
    {
        orderConfirmation = created.Order;

        if (!string.IsNullOrEmpty(created.Order.OrderToken))
        {
            try
            {
                // Envelope shape (task sweep-stale-guest-order-tokens-from-
                // localstorage): {token, createdAt} lets the boot sweep drop
                // tokens of orders the shopper never returns to, without touching
                // tokens still inside the payment-retry window.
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
            // Reuse the link obtained at checkout when available; only pay-per-click
            // retries (expired link) hit the API again.
            if (string.IsNullOrEmpty(paymentPreferenceUrl))
            {
                var token = orderConfirmation.OrderToken;
                var response = await StorefrontService.CreatePaymentPreferenceAsync(orderConfirmation.Id, token);
                paymentPreferenceUrl = response.InitPoint;
            }

            if (!string.IsNullOrEmpty(paymentPreferenceUrl))
            {
                // Defense in depth (task-issue-42): never navigate to an init_point
                // whose host is not an allowlisted MercadoPago checkout host.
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
            // Token may still be in localStorage when Paid (Designer P3).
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
            // Best-effort cleanup.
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
        // Deliberately no identity reset here (OpenSpec 241 task 3.1): ResetStore stays on
        // the same subdomain, so a retained cart id (from a failed delete) retries the
        // delete against the same store on the next empty-cart sync — the desired outcome.
        // A cross-store mismatch would surface as a scoped 404, which the sync already
        // treats as a confirmed delete and releases the identity.
        await CartState.ClearCart();
        NavigationManager.NavigateTo(AppRoutes.MarketplaceStore(Subdomain), forceLoad: false);
    }
}
