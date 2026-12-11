using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using ArggonStores.Shared.Account;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components.Storefront;

public sealed record StorefrontCheckoutOrderCreated(
    EcommerceOrderDto Order,
    string? InitPoint,
    string? PreferenceError);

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

    [Inject]
    private IInternationalTransferConsent DataTransferConsent { get; set; } = default!;

    [Parameter]
    public string Subdomain { get; set; } = string.Empty;

    [Parameter]
    public string? PrefillName { get; set; }

    [Parameter]
    public string? PrefillEmail { get; set; }

    [Parameter]
    public string? PrefillPhone { get; set; }

    [Parameter]
    public bool IsAuthenticated { get; set; }

    [Parameter]
    public string? CustomerAccessToken { get; set; }

    [Parameter]
    public string? AccountsBaseUrl { get; set; }

    [Parameter]
    public EventCallback OnCancel { get; set; }

    [Parameter]
    public EventCallback<StorefrontCheckoutOrderCreated> OnOrderCreated { get; set; }

    private sealed class CheckoutFormModel
    {
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerEmail { get; set; } = string.Empty;
        public string? CustomerPhone { get; set; }
        public string FulfillmentMethod { get; set; } = "Delivery";
        public string PaymentMethod { get; set; } = "Card";
        public string? ShippingAddressLine1 { get; set; }
        public string? ShippingAddressLine2 { get; set; }
        public string? City { get; set; }
        public string? StateOrProvince { get; set; }
        public string? PostalCode { get; set; }
        public string? Notes { get; set; }

        public CreateOrderRequest ToRequest(Guid cartId, string? dataTransferConsentVersion) => new()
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
            Notes = Notes,
            DataTransferConsentVersion = dataTransferConsentVersion
        };
    }

    private CheckoutFormModel model = new();
    private string? errorMessage;
    private bool acceptDataTransferConsent;

    internal const string MissingDataTransferConsentMessage =
        "Tenés que consentir la transferencia de tus datos personales para confirmar el pedido.";

    private bool sessionExpired;
    private bool guestConfirmed;

    private string? expiredForToken;

    internal const string SessionExpiredMessage =
        "No pudimos renovar tu sesión. El pedido se crearía como invitado, sin vincularse a tu cuenta.";

    internal const string GuestConfirmedMessage =
        "Este pedido se creará como invitado, sin vincularse a tu cuenta.";

    private bool isSubmitting;

    private bool deliveryEnabled = true;
    private bool mercadoPagoEnabled = true;
    private string capabilitiesSubdomain = string.Empty;

    private ElementReference customerNameInput;
    private ElementReference checkoutFormContainer;
    private readonly PendingFocus focusCustomerName = PendingFocus.Requested();

    private Task HandleCancel() => OnCancel.InvokeAsync();

    private void ConfirmGuestOrder()
    {
        sessionExpired = false;
        guestConfirmed = true;
    }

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
        await focusCustomerName.RunAsync(RevealAsync);
    }

    private async Task RevealAsync()
    {
        await customerNameInput.FocusAsync().AsTask();
        await JSRuntime.InvokeVoidAsync("window.scrollReveal.intoView", checkoutFormContainer);
    }

    private void HandleFulfillmentChange(ChangeEventArgs e)
    {
        model.FulfillmentMethod = e.Value?.ToString() ?? "Delivery";
        if (model.FulfillmentMethod != "Pickup")
        {
            model.PaymentMethod = "Card";
        }
    }

    private bool IsCashPayment => string.Equals(model.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase);

    private void SelectPaymentMethod(string method) => model.PaymentMethod = method;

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
                errorMessage = "Agregá al menos un producto antes de crear un pedido.";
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
                errorMessage = "Para envío a domicilio necesitamos dirección, ciudad y provincia.";
                return;
            }

            var dataTransferConsentRequired = DataTransferConsent.Current.Enabled;
            if (dataTransferConsentRequired && !acceptDataTransferConsent)
            {
                errorMessage = MissingDataTransferConsentMessage;
                return;
            }

            await CartState.SyncCartWithServer();
            if (!CartState.CurrentCartId.HasValue)
            {
                errorMessage = "Error al sincronizar el carrito. Tus cambios se guardaron localmente.";
                return;
            }

            var orderRequest = model.ToRequest(
                CartState.CurrentCartId.Value,
                dataTransferConsentRequired ? DataTransferConsent.Current.TextVersion : null);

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

            await CartState.ClearCartAfterOrder();

            sessionExpired = false;
            guestConfirmed = false;
            expiredForToken = null;

            await OnOrderCreated.InvokeAsync(new StorefrontCheckoutOrderCreated(order, initPoint, preferenceError));
        }
        catch (ApiException ex) when (DataTransferConsentRejection.Is(ex))
        {
            errorMessage = ex.Message;
            Logger.LogWarning(ex, "Rejected order for storefront {Subdomain}: the data transfer consent is missing or outdated", Subdomain);
        }
        catch (Exception ex)
        {
            errorMessage = "Error al crear la orden. Intentá de nuevo más tarde.";
            Logger.LogWarning(ex, "Error creating order for storefront {Subdomain}", Subdomain);
        }
        finally
        {
            isSubmitting = false;
        }
    }
}
