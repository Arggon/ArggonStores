using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using ArggonStores.Shared.Sales;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components;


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


    [Parameter]
    public bool Show { get; set; }


    [Parameter, EditorRequired]
    public decimal Amount { get; set; }


    [Parameter]
    public EventCallback<CardPaymentOutcome> OnSuccess { get; set; }


    [Parameter]
    public EventCallback<string> OnFailure { get; set; }


    [Parameter]
    public EventCallback<string> OnBrickError { get; set; }


    [Parameter]
    public EventCallback OnBack { get; set; }


    [Parameter]
    public EventCallback OnCancel { get; set; }

    private bool isProcessing;
    private bool wasShowing;
    private IAsyncDisposable? _shortcutHandle;






    public async Task<bool> CheckAvailabilityAsync()
    {
        try
        {
            var config = await PaymentPreferenceService.GetMercadoPagoConfigAsync();
            return config.Enabled;
        }
        catch (Exception ex)
        {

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



                await OnFailure.InvokeAsync(cardResult.ErrorMessage ?? "Error desconocido");
                await JSRuntime.InvokeVoidAsync("MercadoPagoInterop.resolveSubmit", false);
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error processing card payment");
            await OnFailure.InvokeAsync(ex.Message);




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


    public record CardPaymentOutcome
    {
        public CardPaymentOutcome(SaleResponse sale, string? receiptNumber)
        {
            Sale = sale;
            ReceiptNumber = receiptNumber;
        }


        public SaleResponse Sale { get; init; }

        public string? ReceiptNumber { get; init; }
    }
}
