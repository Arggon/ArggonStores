using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components;

// Partial class generated from MercadoPagoPaymentBrick.razor
public partial class MercadoPagoPaymentBrick
{
    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    [Inject]
    private IPaymentPreferenceService PaymentPreferenceService { get; set; } = default!;

    [Inject]
    private ILogger<MercadoPagoPaymentBrick> Logger { get; set; } = default!;

    private const string BrickContainerId = "pos-mercadopago-brick-container";

    [Parameter, EditorRequired]
    public decimal Amount { get; set; }

    [Parameter]
    public EventCallback<MercadoPagoPaymentBrick.PaymentSubmitResult> OnPaymentSubmit { get; set; }

    [Parameter]
    public EventCallback<string> OnError { get; set; }

    [Parameter]
    public EventCallback OnBrickReady { get; set; }

    [Parameter]
    public int MaxInstallments { get; set; } = 12;

    [Parameter]
    public string? PayerEmail { get; set; }

    [Parameter]
    public EventCallback<string> OnBinChange { get; set; }

    private bool IsLoading { get; set; } = true;
    private bool IsBrickReady { get; set; }
    private bool IsSubmitting { get; set; }
    private string? ErrorMessage;
    private string? PublicKey;
    private DotNetObjectReference<MercadoPagoPaymentBrick>? _dotNetRef;

    protected override void OnInitialized()
    {
        _dotNetRef = DotNetObjectReference.Create(this);
    }

    protected override async Task OnInitializedAsync()
    {
        await LoadPaymentPreferenceAsync();
    }

    private async Task LoadPaymentPreferenceAsync()
    {
        try
        {
            IsLoading = true;
            ErrorMessage = null;

            var config = await PaymentPreferenceService.GetMercadoPagoConfigAsync();

            if (!config.Enabled)
            {
                ErrorMessage = "Configuración de Mercado Pago no disponible";
                IsLoading = false;
                return;
            }

            PublicKey = config.PublicKey;

            if (string.IsNullOrEmpty(PublicKey))
            {
                ErrorMessage = "Configuración de Mercado Pago no disponible";
                IsLoading = false;
                return;
            }

            await MountBrickAsync();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error loading MercadoPago config");
            ErrorMessage = "Error al conectar con el servidor de pagos";
            IsLoading = false;
        }
    }

    private async Task MountBrickAsync()
    {
        try
        {
            IsLoading = true;
            StateHasChanged();

            // Register event listeners
            await RegisterEventListenersAsync();

            // Initialize and mount the brick
            var result = await JSRuntime.InvokeAsync<MercadoPagoInitResult>(
                "MercadoPagoInterop.init",
                BrickContainerId,
                PublicKey,
                Amount,
                MaxInstallments,
                PayerEmail
            );

            if (result is { Success: false })
            {
                Logger.LogError("MercadoPago brick init failed: {Error}", result.Error);
                ErrorMessage = result.Error ?? "Error al inicializar el formulario de pago";
                IsLoading = false;
            }

            // The onReady callback will be triggered via DOM event
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error mounting MercadoPago brick");
            ErrorMessage = "Error al inicializar el formulario de pago";
            IsLoading = false;
        }
    }

    private class MercadoPagoInitResult
    {
        public bool Success { get; set; }
        public string? Error { get; set; }
    }

    private async Task RegisterEventListenersAsync()
    {
        // Pass DotNet reference and callback names so JS can invoke Blazor methods
        await JSRuntime.InvokeVoidAsync(
            "MercadoPagoInterop.setCallbacks",
            _dotNetRef,
            "HandleBrickReady",
            "HandleBrickSubmit",
            "HandleBrickError",
            "HandleBinChange"
        );
    }

    [JSInvokable]
    public void HandleBrickReady()
    {
        IsLoading = false;
        IsBrickReady = true;
        InvokeAsync(StateHasChanged);
        OnBrickReady.InvokeAsync();
    }

    [JSInvokable]
    public async Task HandleBrickSubmit(string paymentMethodId, object formData)
    {
        IsSubmitting = true;
        await InvokeAsync(StateHasChanged);

        try
        {
            var result = new PaymentSubmitResult
            {
                SelectedPaymentMethod = paymentMethodId,
                FormData = (System.Text.Json.JsonElement)formData,
                Success = true
            };

            await OnPaymentSubmit.InvokeAsync(result);

            await JSRuntime.InvokeVoidAsync("MercadoPagoInterop.resolveSubmit", true);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error in payment submit");
            await JSRuntime.InvokeVoidAsync("MercadoPagoInterop.resolveSubmit", false);
            await OnError.InvokeAsync("Error al procesar el pago");
        }
        finally
        {
            IsSubmitting = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    [JSInvokable]
    public void HandleBrickError(string errorMessage)
    {
        ErrorMessage = errorMessage;
        OnError.InvokeAsync(errorMessage);
    }

    [JSInvokable]
    public void HandleBinChange(string bin)
    {
        OnBinChange.InvokeAsync(bin);
    }

    public async Task UpdateAmountAsync(decimal newAmount)
    {
        if (newAmount != Amount)
        {
            Amount = newAmount;
            if (IsBrickReady)
            {
                await JSRuntime.InvokeVoidAsync("MercadoPagoInterop.updateAmount", newAmount);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await JSRuntime.InvokeVoidAsync("MercadoPagoInterop.unmount");
        }
        catch (JSDisconnectedException)
        {
            // Circuit/WebView is gone during disposal — nothing to unmount.
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to unmount Mercado Pago payment brick during disposal.");
        }
        finally
        {
            _dotNetRef?.Dispose();
        }
    }

    public class PaymentSubmitResult
    {
        public string SelectedPaymentMethod { get; set; } = "card";
        public System.Text.Json.JsonElement? FormData { get; set; }
        public bool Success { get; set; }
    }
}
