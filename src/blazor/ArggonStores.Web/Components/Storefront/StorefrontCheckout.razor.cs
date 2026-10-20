using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using ArggonStores.Shared.Account;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components.Storefront;

/// <summary>Result handed to the page when the checkout creates an order.</summary>
/// <param name="Order">The created order.</param>
/// <param name="InitPoint">Payment preference URL, or null when the preference call failed.</param>
/// <param name="PreferenceError">
/// User-facing message when the order was created but the payment preference failed
/// (the order itself succeeded — not a fatal checkout error).
/// </param>
public sealed record StorefrontCheckoutOrderCreated(
    EcommerceOrderDto Order,
    string? InitPoint,
    string? PreferenceError);

/// <summary>
/// Storefront checkout form (OpenSpec refactor-storefront-checkout-extraction,
/// design D1): owns the order-local <c>CheckoutFormModel</c>, inline validation,
/// submit state, and the reveal choreography (scroll-into-view + focus,
/// spec-customer-checkout-042). Parent → child state is passed as explicit
/// parameters (store/customer context); child → parent is <see cref="EventCallback{T}"/>
/// only — the component never writes to its own parameters and no CascadingValue
/// is used. The page owns the confirmation / payment-return state and keeps
/// HandlePayNow, since it operates on the confirmation screen's order.
/// Store commerce capabilities (spec store-commerce-capabilities-140): the
/// component resolves the store's public payload itself (via the cached
/// marketplace client) — delivery disabled removes the Delivery option and
/// MercadoPago disabled skips the payment-preference call. Flags fail open
/// (default enabled) when the payload cannot be resolved; the API keeps the
/// final say server-side.
///
/// Expired-token recovery (task-checkout-expired-token-guest-fallback): the
/// customer-token order call is a raw-header request that does not participate in
/// the session's reactive 401 recovery — and the API's storefront order endpoint is
/// [AllowAnonymous], so an expired bearer never answers 401: the order is silently
/// created as a guest (the exact bug). An authenticated checkout therefore runs a
/// proactive silent refresh (<see cref="ICustomerSessionState.TrySilentRefreshAsync"/>)
/// before creating the order and sends the RENEWED token. When the renewal fails,
/// the stale bearer is never sent: the checkout shows an explicit state (session
/// could not be renewed — the order would be placed without your account) where the
/// shopper must explicitly confirm continuing as guest, or follow the sign-in link.
/// The <see cref="ICustomerSessionState"/> injection is behavior (recovery), not
/// customer-context display — that still arrives via parameters (design D1); the
/// cart aside makes the same injection.
/// </summary>
public partial class StorefrontCheckout : ComponentBase
{
    [Inject]
    private IStorefrontCartState CartState { get; set; } = default!;

    [Inject]
    private IStorefrontService StorefrontService { get; set; } = default!;

    [Inject]
    private IMarketplaceClientService MarketplaceClient { get; set; } = default!;

    [Inject]
    private ILogger<StorefrontCheckout> Logger { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    [Inject]
    private ICustomerSessionState CustomerSession { get; set; } = default!;

    /// <summary>Store subdomain used to scope order creation.</summary>
    [Parameter]
    public string Subdomain { get; set; } = string.Empty;

    /// <summary>Customer profile prefill (empty for guests). Only empty form
    /// fields are filled, so shopper edits are never clobbered.</summary>
    [Parameter]
    public string? PrefillName { get; set; }

    [Parameter]
    public string? PrefillEmail { get; set; }

    [Parameter]
    public string? PrefillPhone { get; set; }

    /// <summary>Whether a customer session is active (shows the AddressSelector).</summary>
    [Parameter]
    public bool IsAuthenticated { get; set; }

    /// <summary>
    /// Customer bearer token for the customer-linked order, or null/empty for a guest.
    /// Passed explicitly from the catalog like the other customer-context parameters
    /// (design D1); order creation carries it exactly like the cart upsert already does,
    /// so the API stamps the order with the customer id
    /// (bug-storefront-signed-in-orders-saved-as-guest).
    /// </summary>
    [Parameter]
    public string? CustomerAccessToken { get; set; }

    /// <summary>
    /// Accounts host base URL for the sign-in link in the session-expired state
    /// (same parameter the cart aside carries; null/empty hides the link).
    /// </summary>
    [Parameter]
    public string? AccountsBaseUrl { get; set; }

    /// <summary>Raised when the shopper cancels the checkout; the page hides the form.</summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    /// <summary>Raised after the order is created (and cleared from the cart); the page
    /// stores the confirmation, saves the order token, and owns the payment redirect.</summary>
    [Parameter]
    public EventCallback<StorefrontCheckoutOrderCreated> OnOrderCreated { get; set; }

    /// <summary>
    /// Order-local, mutable checkout form state. Edits here NEVER write back to the
    /// customer profile — the only profile write from checkout is the explicit
    /// save-address action in <see cref="AddressSelector"/>.
    /// </summary>
    private sealed class CheckoutFormModel
    {
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerEmail { get; set; } = string.Empty;
        public string? CustomerPhone { get; set; }
        public string FulfillmentMethod { get; set; } = "Delivery";
        // task-pickup-cash-payment: online MercadoPago is the default; "Cash" is
        // only selectable for Pickup orders (the selector is hidden for Delivery
        // and switching away from Pickup snaps back to online).
        public string PaymentMethod { get; set; } = "Card";
        public string? ShippingAddressLine1 { get; set; }
        public string? ShippingAddressLine2 { get; set; }
        public string? City { get; set; }
        public string? StateOrProvince { get; set; }
        public string? PostalCode { get; set; }
        public string? Notes { get; set; }

        public CreateOrderRequest ToRequest(Guid cartId) => new()
        {
            CartId = cartId,
            CustomerName = CustomerName,
            CustomerEmail = CustomerEmail,
            CustomerPhone = CustomerPhone,
            FulfillmentMethod = FulfillmentMethod,
            PaymentMethod = PaymentMethod,
            ShippingAddressLine1 = ShippingAddressLine1,
            ShippingAddressLine2 = ShippingAddressLine2,
            City = City,
            StateOrProvince = StateOrProvince,
            PostalCode = PostalCode,
            Notes = Notes
        };
    }

    private CheckoutFormModel model = new();
    private string? errorMessage;

    // Expired-token explicit state (task-checkout-expired-token-guest-fallback).
    // sessionExpired: the pre-order silent refresh failed — the order would degrade
    // to a guest order, so the submission stops and this state asks the shopper to
    // choose. guestConfirmed: the shopper explicitly accepted a guest order after
    // that failure, so the next confirmation creates it WITHOUT another recovery
    // attempt (an explicit choice, never a silent fallback). Both reset when the
    // session becomes healthy again (OnParametersSet) and after an order is created.
    private bool sessionExpired;
    private bool guestConfirmed;

    // The access token whose renewal failed. The explicit state must survive the
    // catalog's OnChange re-renders while the failure still stands — in the
    // recoverable classification the session is KEPT, so the session-checkout
    // parameters still look healthy (same stale token) and a naive
    // "authenticated again" reset would wipe the alert the instant it renders.
    // The reset fires only when the session holds a DIFFERENT (renewed) token.
    private string? expiredForToken;

    /// <summary>Notice shown when the session could not be renewed at submit:
    /// names the guest consequence and offers the explicit ways out.</summary>
    internal const string SessionExpiredMessage =
        "No pudimos renovar tu sesión. El pedido se crearía como invitado, sin vincularse a tu cuenta.";

    /// <summary>Neutral note while the shopper's explicit guest choice is pending
    /// confirmation, so the confirm control's action stays honest.</summary>
    internal const string GuestConfirmedMessage =
        "Este pedido se creará como invitado, sin vincularse a tu cuenta.";

    // In-flight submission guard (bug-checkout-double-submit-guard; requirement
    // "A single confirmation creates a single order" in spec-customer-checkout-042):
    // one gesture creates exactly one order. The confirm control stays enabled while
    // the submission awaits the round-trip, so a second click (or a second Enter)
    // used to start a second submission against a cart the first order POST already
    // removed server-side (bug-issue-58) — a 404 shown over a successful order, and
    // the "did my order go through?" confusion. The flag is set synchronously before
    // the first await (so the re-render that follows the event disables the button)
    // and released on every exit through the finally below.
    private bool isSubmitting;

    // Store commerce capabilities (spec store-commerce-capabilities-140): resolved
    // from the public store payload for the checkout's Subdomain. Both default to
    // true so a failed lookup keeps today's behavior (fail open at the UI — the
    // API still rejects a Delivery order or a payment preference when the store
    // has the capability off).
    private bool deliveryEnabled = true;
    private bool mercadoPagoEnabled = true;
    private string capabilitiesSubdomain = string.Empty;

    // The form (and its first input) mounts only when revealed, so the initial
    // render defers the reveal choreography (scroll-into-view + focus) to
    // OnAfterRenderAsync via the pending-focus flag.
    private ElementReference customerNameInput;
    private ElementReference checkoutFormContainer;
    private readonly PendingFocus focusCustomerName = PendingFocus.Requested();

    private Task HandleCancel() => OnCancel.InvokeAsync();

    /// <summary>
    /// The explicit "continue as guest" acceptance
    /// (task-checkout-expired-token-guest-fallback): the ONLY path that turns a
    /// failed session renewal into a guest order. Swaps the alert for the neutral
    /// pending note so the confirm control's action stays stated and honest.
    /// </summary>
    private void ConfirmGuestOrder()
    {
        sessionExpired = false;
        guestConfirmed = true;
        // expiredForToken deliberately stays: with the recoverable classification the
        // session is kept holding the SAME stale token, and clearing the marker would
        // let the next parent re-render read that as "healthy again" and wipe the
        // pending guest note. Only a genuinely renewed token (or a created order)
        // clears it.
    }

    /// <summary>Sign-in link for the session-expired state; same construction the
    /// cart aside uses. Null when the accounts host is not configured (no link).</summary>
    internal string? LoginUrl =>
        string.IsNullOrEmpty(AccountsBaseUrl) ? null : AccountsBaseUrl.TrimEnd('/') + "/login";

    protected override async Task OnInitializedAsync()
    {
        await LoadStoreCapabilitiesAsync();
    }

    protected override void OnInitialized() => ApplyPrefill();

    protected override void OnParametersSet()
    {
        ApplyPrefill();
        // The session became healthy again (a later refresh/recovery succeeded or the
        // shopper signed in): the explicit guest choice must not outlive the failure
        // that forced it — the next confirmation goes through the authenticated path
        // again. Comparing the session's live token against the one that failed keeps
        // the state stable across the parent's re-renders while the renewal is still
        // failing (the recoverable classification keeps the session AND the stale
        // token, which must not read as "healthy again").
        if (CustomerSession.IsAuthenticated
            && !string.IsNullOrEmpty(CustomerSession.AccessToken)
            && !string.Equals(CustomerSession.AccessToken, expiredForToken, StringComparison.Ordinal))
        {
            sessionExpired = false;
            guestConfirmed = false;
            expiredForToken = null;
        }
    }

    protected override async Task OnParametersSetAsync()
    {
        // Same-template SPA navigation to another store: re-resolve that store's
        // capabilities (the page-level subdomain-change reset does not reach this
        // child).
        if (!string.Equals(Subdomain, capabilitiesSubdomain, StringComparison.Ordinal))
        {
            await LoadStoreCapabilitiesAsync();
        }
    }

    private async Task LoadStoreCapabilitiesAsync()
    {
        if (string.IsNullOrWhiteSpace(Subdomain))
        {
            return;
        }

        capabilitiesSubdomain = Subdomain;
        try
        {
            var result = await MarketplaceClient.GetPublicStoreAsync(Subdomain);
            var store = result.Data;
            if (store is not null)
            {
                deliveryEnabled = store.DeliveryEnabled;
                mercadoPagoEnabled = store.MercadoPagoEnabled;
                // A checkout that mounted while the store still looked delivery-enabled
                // snaps its (still untouched) fulfillment default to Pickup.
                if (!deliveryEnabled && model.FulfillmentMethod == "Delivery")
                {
                    model.FulfillmentMethod = "Pickup";
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(
                ex,
                "Could not resolve store capabilities for storefront {Subdomain}; checkout keeps all options",
                Subdomain);
        }
    }

    /// <summary>
    /// Pre-fills the checkout form from the parent-supplied customer profile data.
    /// Only empty fields are filled, so edits the shopper already made are never
    /// clobbered.
    /// </summary>
    private void ApplyPrefill()
    {
        if (!string.IsNullOrWhiteSpace(PrefillName) && string.IsNullOrWhiteSpace(model.CustomerName))
            model.CustomerName = PrefillName;
        if (!string.IsNullOrWhiteSpace(PrefillEmail) && string.IsNullOrWhiteSpace(model.CustomerEmail))
            model.CustomerEmail = PrefillEmail;
        if (!string.IsNullOrWhiteSpace(PrefillPhone) && string.IsNullOrWhiteSpace(model.CustomerPhone))
            model.CustomerPhone = PrefillPhone;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // PendingFocus resets the flag before awaiting so a re-render during
        // the reveal choreography doesn't double-invoke it — the scroll and the
        // focus are one unit consumed through the same pending request.
        await focusCustomerName.RunAsync(RevealAsync);
    }

    /// <summary>
    /// Reveal choreography (spec-customer-checkout-042): the revealed form must
    /// be scrolled into view AND keyboard focus must land on the customer name
    /// field. Focus runs first — Blazor's FocusAsync triggers the browser's
    /// native INSTANT focus-scroll, which would cancel an in-flight smooth
    /// scroll if it came second — then the explicit scrollIntoView settles the
    /// form smoothly at its final position. Header clearance is CSS-side: the
    /// container's <c>scroll-mt-24</c> (96px) clears the 64px sticky public
    /// header, and the JS helper picks smooth vs instant from
    /// prefers-reduced-motion (the html element's global scroll-smooth only
    /// animates CSS-triggered scrolls, so the explicit option is what makes the
    /// reduced-motion fallback observable).
    /// </summary>
    private async Task RevealAsync()
    {
        await customerNameInput.FocusAsync().AsTask();
        await JSRuntime.InvokeVoidAsync("window.scrollReveal.intoView", checkoutFormContainer);
    }

    private void HandleFulfillmentChange(ChangeEventArgs e)
    {
        model.FulfillmentMethod = e.Value?.ToString() ?? "Delivery";
        // task-pickup-cash-payment: cash is collected at the counter, so it only
        // exists for Pickup — switching to Delivery snaps the payment back online.
        if (model.FulfillmentMethod != "Pickup")
        {
            model.PaymentMethod = "Card";
        }
    }

    /// <summary>Selected payment method for the current form ("Card" online / "Cash"
    /// at pickup). Cash submits skip the payment-preference call entirely.</summary>
    private bool IsCashPayment => string.Equals(model.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase);

    private void SelectPaymentMethod(string method) => model.PaymentMethod = method;

    // Option-card styling follows the CheckoutPaymentModal method-button pattern:
    // the selected option carries the primary gradient, the other stays outlined.
    private string PaymentOptionClass(string method) => model.PaymentMethod == method
        ? "w-full py-3 px-4 inline-flex items-center justify-center gap-2 rounded-xl bg-gradient-to-br from-primary to-primary-container text-on-primary shadow-lg hover:shadow-xl active:scale-[0.98] transition-all duration-200 text-sm font-semibold min-h-[48px]"
        : "w-full py-3 px-4 inline-flex items-center justify-center gap-2 rounded-xl border border-outline-variant bg-surface text-on-surface hover:bg-surface-container-low active:scale-[0.98] transition-all duration-200 text-sm font-medium min-h-[48px]";

    private void HandleAddressSelected(CustomerAddressDto address)
    {
        model.ShippingAddressLine1 = address.Line1;
        model.ShippingAddressLine2 = address.Line2;
        model.City = address.City;
        model.StateOrProvince = address.StateOrProvince;
        model.PostalCode = address.PostalCode;
    }

    private CustomerAddressRequest BuildCurrentAddressRequest() => new()
    {
        Line1 = model.ShippingAddressLine1 ?? string.Empty,
        Line2 = model.ShippingAddressLine2,
        City = model.City ?? string.Empty,
        StateOrProvince = model.StateOrProvince ?? string.Empty,
        PostalCode = model.PostalCode
    };

    private async Task SubmitOrder()
    {
        // A submission is already in flight: this second activation is a no-op. The
        // check precedes errorMessage = null so a repeat can never wipe the outcome
        // the in-flight submission is about to report.
        if (isSubmitting)
        {
            return;
        }

        isSubmitting = true;
        errorMessage = null;

        try
        {
            if (CartState.Items.Count == 0)
            {
                errorMessage = "Agrega al menos un producto antes de crear un pedido.";
                return;
            }

            if (string.IsNullOrWhiteSpace(model.CustomerName) || string.IsNullOrWhiteSpace(model.CustomerEmail))
            {
                errorMessage = "El nombre y email del cliente son requeridos.";
                return;
            }

            if (model.FulfillmentMethod == "Delivery" &&
                (string.IsNullOrWhiteSpace(model.ShippingAddressLine1) ||
                 string.IsNullOrWhiteSpace(model.City) ||
                 string.IsNullOrWhiteSpace(model.StateOrProvince)))
            {
                errorMessage = "Los pedidos con delivery requieren dirección, ciudad y provincia.";
                return;
            }

            // Submit barrier (task-coalesce-storefront-cart-sync-upserts-on-add): the
            // gated sync awaits any queued/in-flight synchronization before it returns,
            // and issues a real upsert ONLY when the cart holds unsynced changes — the
            // common case (the add's own sync already succeeded) skips the redundant
            // re-upsert, so the order POST below leaves with no cart request in flight
            // and CurrentCartId is the identity that upsert established.
            await CartState.SyncCartWithServer();
            if (!CartState.CurrentCartId.HasValue)
            {
                errorMessage = "Error al sincronizar el carrito. Tus cambios se guardaron localmente.";
                return;
            }

            var orderRequest = model.ToRequest(CartState.CurrentCartId.Value);

            // Expired-token recovery (task-checkout-expired-token-guest-fallback):
            // resolve the credential for THIS order. A guest goes straight to the
            // anonymous order, unchanged. An authenticated checkout renews the session
            // first — the raw-header order call below does not participate in the
            // session's reactive 401 recovery, and the API's [AllowAnonymous] order
            // endpoint answers an expired bearer with a silently guest-stamped order
            // rather than a 401, so recovery must be proactive here. A failed renewal
            // NEVER sends the stale bearer: the explicit sessionExpired state takes
            // over and only the shopper's explicit guest confirmation can produce a
            // guest order from an authenticated checkout.
            string? orderBearerToken;
            if (string.IsNullOrEmpty(CustomerAccessToken) || guestConfirmed)
            {
                orderBearerToken = null;
            }
            else
            {
                var renewed = await CustomerSession.TrySilentRefreshAsync();
                if (renewed && !string.IsNullOrEmpty(CustomerSession.AccessToken))
                {
                    // The renewed token is the one that leaves the client — the
                    // parameter snapshot can be minutes old on a long form.
                    orderBearerToken = CustomerSession.AccessToken;
                }
                else
                {
                    sessionExpired = true;
                    expiredForToken = CustomerAccessToken;
                    return;
                }
            }

            var order = string.IsNullOrEmpty(orderBearerToken)
                ? await StorefrontService.CreateOrderAsync(orderRequest, Subdomain)
                : await StorefrontService.CreateOrderAsCustomerAsync(orderRequest, orderBearerToken, Subdomain);

            // Store commerce capabilities (spec store-commerce-capabilities-140):
            // with MercadoPago disabled for this store no payment preference is
            // requested — the order stands and the confirmation offers the
            // pay-on-coordination path instead of "Pagar Ahora".
            // task-pickup-cash-payment: cash orders skip the preference call too
            // (even when MP is enabled) — they have no MercadoPago transaction and
            // are collected at the counter; the confirmation shows the efectivo copy.
            string? initPoint = null;
            string? preferenceError = null;
            if (mercadoPagoEnabled && !IsCashPayment)
            {
                try
                {
                    var prefResponse = await StorefrontService.CreatePaymentPreferenceAsync(order.Id, order.OrderToken);
                    initPoint = prefResponse.InitPoint;
                }
                catch (Exception ex)
                {
                    preferenceError = "La orden se creó pero hubo un error al generar el enlace de pago. Contactá al vendedor.";
                    Logger.LogWarning(ex, "Error creating payment preference for order {OrderId}", order.Id);
                }
            }

            // bug-issue-58: order creation already removed the server cart; clearing
            // locally must not issue a DELETE (guaranteed 404 round-trip).
            await CartState.ClearCartAfterOrder();

            // A created order consumes the pending explicit state: the confirmation
            // replaces the form and a later order starts clean.
            sessionExpired = false;
            guestConfirmed = false;
            expiredForToken = null;

            await OnOrderCreated.InvokeAsync(new StorefrontCheckoutOrderCreated(order, initPoint, preferenceError));
        }
        catch (Exception ex)
        {
            errorMessage = "Error al crear la orden. Intentá de nuevo más tarde.";
            Logger.LogWarning(ex, "Error creating order for storefront {Subdomain}", Subdomain);
        }
        finally
        {
            // Released on every exit (validation, sync failure, order failure,
            // success): the confirm control must never stay stuck disabled.
            isSubmitting = false;
        }
    }
}
