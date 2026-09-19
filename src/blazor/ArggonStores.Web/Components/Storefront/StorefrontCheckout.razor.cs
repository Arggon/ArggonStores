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
/// </summary>
public partial class StorefrontCheckout : ComponentBase
{
    [Inject]
    private IStorefrontCartState CartState { get; set; } = default!;

    [Inject]
    private IStorefrontService StorefrontService { get; set; } = default!;

    [Inject]
    private ILogger<StorefrontCheckout> Logger { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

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

    // The form (and its first input) mounts only when revealed, so the initial
    // render defers the reveal choreography (scroll-into-view + focus) to
    // OnAfterRenderAsync via the pending-focus flag.
    private ElementReference customerNameInput;
    private ElementReference checkoutFormContainer;
    private readonly PendingFocus focusCustomerName = PendingFocus.Requested();

    private Task HandleCancel() => OnCancel.InvokeAsync();

    protected override void OnInitialized() => ApplyPrefill();

    protected override void OnParametersSet() => ApplyPrefill();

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
    }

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
        errorMessage = null;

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

        try
        {
            await CartState.SyncCartWithServer();
            if (!CartState.CurrentCartId.HasValue)
            {
                errorMessage = "Error al sincronizar el carrito. Tus cambios se guardaron localmente.";
                return;
            }

            var order = await StorefrontService.CreateOrderAsync(model.ToRequest(CartState.CurrentCartId.Value), Subdomain);

            string? initPoint = null;
            string? preferenceError = null;
            try
            {
                var prefResponse = await StorefrontService.CreatePaymentPreferenceAsync(order.Id, order.OrderToken);
                initPoint = prefResponse.InitPoint;
            }
            catch (Exception ex)
            {
                preferenceError = "La orden se creó pero hubo un error al generar el enlace de pago. Contacta al vendedor.";
                Logger.LogWarning(ex, "Error creating payment preference for order {OrderId}", order.Id);
            }

            // bug-issue-58: order creation already removed the server cart; clearing
            // locally must not issue a DELETE (guaranteed 404 round-trip).
            await CartState.ClearCartAfterOrder();

            await OnOrderCreated.InvokeAsync(new StorefrontCheckoutOrderCreated(order, initPoint, preferenceError));
        }
        catch (Exception ex)
        {
            errorMessage = "Error al crear la orden. Intenta de nuevo más tarde.";
            Logger.LogWarning(ex, "Error creating order for storefront {Subdomain}", Subdomain);
        }
    }
}
