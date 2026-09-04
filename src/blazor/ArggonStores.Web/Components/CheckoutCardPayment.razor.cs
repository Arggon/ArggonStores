using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using ArggonStores.Shared.Sales;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components;

// Partial class generated from CheckoutCardPayment.razor
public partial class CheckoutCardPayment
{
    [Inject]
    private IPaymentPreferenceService PaymentPreferenceService { get; set; } = default!;

    [Inject]
    private ICheckoutFacade CheckoutFacade { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    [Inject]
    private IKeyboardShortcutService KeyboardShortcutService { get; set; } = default!;

    [Inject]
    private ILogger<CheckoutCardPayment> Logger { get; set; } = default!;

    /// <summary>Whether the card payment overlay is visible.</summary>
    [Parameter]
    public bool Show { get; set; }

    /// <summary>Cart total to charge.</summary>
    [Parameter, EditorRequired]
    public decimal Amount { get; set; }

    /// <summary>Successful payment: the completed sale and its receipt number.</summary>
    [Parameter]
    public EventCallback<CardPaymentOutcome> OnSuccess { get; set; }

    /// <summary>Payment processing failed (declined or facade error message).</summary>
    [Parameter]
    public EventCallback<string> OnFailure { get; set; }

    /// <summary>The MercadoPago brick itself reported an error (form/SDK level).</summary>
    [Parameter]
    public EventCallback<string> OnBrickError { get; set; }

    /// <summary>Back to the payment-method selection (Volver button).</summary>
    [Parameter]
    public EventCallback OnBack { get; set; }

    /// <summary>Close the card flow entirely (close button / Escape).</summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    private bool isProcessing;
    private bool wasShowing;
    private IAsyncDisposable? _shortcutHandle;

    /// <summary>
    /// Checks whether the store has card payments enabled (MercadoPago config).
    /// Absorbs the gate the checkout page used to run when opening the payment
    /// modal; configuration failures disable the card option.
    /// </summary>
    public async Task<bool> CheckAvailabilityAsync()
    {
        try
        {
            var config = await PaymentPreferenceService.GetMercadoPagoConfigAsync();
            return config.Enabled;
        }
        catch (Exception ex)
        {
            // Availability check is best-effort; failure simply disables the card option.
            Logger.LogWarning(ex, "Error checking MercadoPago config availability");
            return false;
        }
    }

    protected override async Task OnInitializedAsync()
    {
        _shortcutHandle = await KeyboardShortcutService.RegisterAsync(
            new KeyBinding("Escape"),
            async _ => await OnCancelInternal(),
            priority: 100,
            canExecute: () => Show);
    }

    protected override void OnParametersSet()
    {
        var closing = wasShowing && !Show;
        wasShowing = Show;
        if (closing)
        {
            isProcessing = false;
        }
    }

    private async Task HandleBrickError(string error)
    {
        await OnBrickError.InvokeAsync(error);
    }

    private async Task HandlePaymentSubmit(MercadoPagoPaymentBrick.PaymentSubmitResult result)
    {
        if (isProcessing) return;

        isProcessing = true;
        try
        {
            var formData = result.FormData;
            var token = formData?.TryGetProperty("token", out var t) == true ? t.GetString() : null;
            var paymentMethodId = formData?.TryGetProperty("payment_method_id", out var pm) == true ? pm.GetString() : null;
            var installments = formData?.TryGetProperty("installments", out var inst) == true ? inst.GetInt32() : 1;
            var issuerId = formData?.TryGetProperty("issuer_id", out var iss) == true ? iss.GetString() : null;
            string? payerEmail = null;
            if (formData?.TryGetProperty("payer", out var payer) == true && payer.TryGetProperty("email", out var email))
            {
                payerEmail = email.GetString();
            }

            var cardResult = await CheckoutFacade.ProcessCardPaymentAsync(new CardPaymentInput(
                token ?? string.Empty,
                paymentMethodId ?? "card",
                installments,
                issuerId,
                payerEmail));

            if (cardResult.Success && cardResult.Sale is not null)
            {
                await OnSuccess.InvokeAsync(new CardPaymentOutcome(cardResult.Sale, cardResult.ReceiptNumber));
                if (cardResult.ShouldResolveSubmit)
                {
                    await JSRuntime.InvokeVoidAsync("MercadoPagoInterop.resolveSubmit", true);
                }
            }
            else
            {
                // Always release the brick's submit promise on failure — the old
                // page code resolved false unconditionally; ShouldResolveSubmit
                // is false on failures, so this must not be gated on it.
                await OnFailure.InvokeAsync(cardResult.ErrorMessage ?? "Error desconocido");
                await JSRuntime.InvokeVoidAsync("MercadoPagoInterop.resolveSubmit", false);
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error processing card payment");
            await OnFailure.InvokeAsync(ex.Message);
            // Unexpected failures always release the brick's submit promise.
            // Deliberate swallow: best-effort release of the brick's submit promise during
            // failure handling; the primary error is already surfaced via OnFailure above,
            // and a failed release during teardown must not mask it.
            try { await JSRuntime.InvokeVoidAsync("MercadoPagoInterop.resolveSubmit", false); } catch { }
        }
        finally
        {
            isProcessing = false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_shortcutHandle != null)
            await _shortcutHandle.DisposeAsync();
    }

    /// <summary>Outcome data reported to the checkout page on a successful card payment.</summary>
    public record CardPaymentOutcome
    {
        public CardPaymentOutcome(SaleResponse sale, string? receiptNumber)
        {
            Sale = sale;
            ReceiptNumber = receiptNumber;
        }

        /// <summary>The completed sale.</summary>
        public SaleResponse Sale { get; init; }
        /// <summary>Human-readable receipt number.</summary>
        public string? ReceiptNumber { get; init; }
    }
}
