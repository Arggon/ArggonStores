using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Components;
using ArggonStores.Web.Components;
using ArggonStores.Shared.CashShift;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Pages;

// Partial class generated from Checkout.razor
public partial class Checkout
{
    [Inject]
    private ICartState CartState { get; set; } = default!;

    [Inject]
    private ICheckoutFacade CheckoutFacade { get; set; } = default!;

    [Inject]
    private IAuthState AuthState { get; set; } = default!;

    [Inject]
    private IProductService ProductService { get; set; } = default!;

    [Inject]
    private IBarcodeScanService BarcodeScanService { get; set; } = default!;

    [Inject]
    private ILogger<Checkout> Logger { get; set; } = default!;

    [Inject]
    private IShiftActionService ShiftActionService { get; set; } = default!;

    // Only to subscribe to the quick-add hotkeys' out-of-stock refusal (they are
    // bound in the POS layout, which has no toast surface).
    [Inject]
    private IPosQuickAddService QuickAddService { get; set; } = default!;

    private string? statusMessage;
    private bool statusIsError;

    // task-pos-surface-silent-failures-to-cashier: neutral (non-error) notices
    // such as a skipped overlapping scan render with the info style, distinct
    // from success confirmations and error alerts.
    private ToastType statusType = ToastType.Success;

    private void ShowStatus(string message, bool isError = false)
    {
        statusMessage = message;
        statusIsError = isError;
        statusType = isError ? ToastType.Error : ToastType.Success;
    }

    private void ShowInfoStatus(string message)
    {
        statusMessage = message;
        statusIsError = false;
        statusType = ToastType.Info;
    }

    private bool showAddModal;
    private bool showPaymentModal;
    private bool showCardPayment;
    private bool isLoadingShift;
    private bool _isProcessingScan;
    private ProductDto? selectedProduct;
    private SaleResponse? completedSale;
    private CashShiftResponse? currentShift;
    private OpenShiftModal? openShiftModal;
    private CloseShiftScreen? closeShiftScreen;
    private CashMovementModal? cashMovementModal;
    private CheckoutCardPayment? cardPayment;

    // A new instance per rejected submission so the payment modal re-shows even
    // an identical message on a later attempt (bug-pos-scan-out-of-stock-silent-add).
    private CheckoutPaymentModal.PaymentSubmissionFailure? paymentFailure;

    private SaleResponse? receiptPreviewSale;
    private byte[]? receiptPreviewPdf;

    private bool cardPaymentEnabled;

    // ProductSearch routes weight products through OnWeightRequired and unit
    // products through OnProductSelect, but both open the same modal: it derives
    // weight-vs-unit from the product (PosAddItemModal), so one handler and one
    // show flag cover the search path, the barcode path and the confirm flow.
    private void HandleAddItem(ProductDto product)
    {
        selectedProduct = product;
        showAddModal = true;
    }

    // A search row refused for zero stock still carries the freshest stock data the
    // page has seen for that product (ProductSearch fetches it), and the refusal never
    // reaches AddItem — so this converges the cart line's recorded snapshot here
    // (task-snapshot-refresh-upfront-paths), keeping the line's caps honest. No notice
    // is raised: the search surface shows its own stock toast, one message per path.
    private async Task HandleOutOfStockRow(ProductDto product)
        => await CartState.RefreshStockSnapshot(product);

    private async Task ConfirmAdd(decimal quantity)
    {
        if (selectedProduct != null)
        {
            // The modal hands over kilograms in weight mode and an exact whole
            // number of units in unit mode (the stepper snaps to the unit grid).
            var isWeightProduct = selectedProduct.UnitType == "Weight";
            try
            {
                // PosAddItemModal already refuses an over-stock draft itself (canAdd),
                // so a refusal here means the available stock changed between the
                // modal's last render and this commit — a quick-add of the same product
                // in between, or a sale in a sibling tab. The cart owns that rule and
                // reports it as a typed outcome instead of throwing, so the cashier gets
                // the one existing notice rather than a silent no-op.
                var outcome = await CartState.AddItem(
                    selectedProduct,
                    isWeightProduct ? quantity : null,
                    isWeightProduct ? 1 : (int)quantity);
                if (outcome == CartAddOutcome.OutOfStock)
                {
                    ShowOutOfStockStatus();
                    return;
                }
            }
            catch (Exception ex)
            {
                await DispatchExceptionAsync(ex);
                return;
            }
            showAddModal = false;
        }
        selectedProduct = null;
    }

    // One copy, one tone for the whole POS refusal (search rows, scanner, the
    // add-item modal, the quick-add hotkeys) — the notice established by
    // bug-pos-scan-out-of-stock-silent-add. Never a modal: the cashier keeps selling.
    private void ShowOutOfStockStatus() => ShowStatus("Producto sin stock", isError: true);

    // The quick-add hotkeys are dispatched from the POS layout's keyboard listener, so
    // this runs outside the Blazor event pipeline: the render must be marshalled, the
    // same shape as OnCartStateChanged and the scanner's notices.
    private void OnQuickAddOutOfStockRefused()
    {
        ShowOutOfStockStatus();
        _ = InvokeAsync(StateHasChanged);
    }

    private async Task ShowPaymentOptions()
    {
        if (CartState.Items.Count == 0) return;
        // A fresh payment attempt starts clean: drop the previous failure so the
        // modal opens without a stale error message.
        paymentFailure = null;
        // Card-availability gate lives in the card payment component
        // (IPaymentPreferenceService); a failure disables the card option.
        if (cardPayment is not null)
        {
            cardPaymentEnabled = await cardPayment.CheckAvailabilityAsync();
        }
        showPaymentModal = true;
    }

    private void SelectCard()
    {
        showPaymentModal = false;
        showCardPayment = true;
    }

    private void BackToPaymentOptions()
    {
        showCardPayment = false;
        showPaymentModal = true;
    }

    private void CloseCardPayment()
    {
        showCardPayment = false;
    }

    private void HandleCardPaymentSuccess(CheckoutCardPayment.CardPaymentOutcome outcome)
    {
        // Cart clearing happens in the facade (ProcessCardPaymentAsync).
        completedSale = outcome.Sale;
        ShowStatus($"Venta #{outcome.ReceiptNumber} completada (Tarjeta)");
        showCardPayment = false;
    }

    private void HandleCardPaymentFailure(string error)
    {
        ShowStatus($"Error en pago con tarjeta: {error}", isError: true);
        showCardPayment = false;
    }

    private void HandleCardBrickError(string error)
    {
        ShowStatus($"Error: {error}", isError: true);
    }

    private async Task CompleteSale((decimal CashTendered, string PaymentMethod) payment)
    {
        var result = await CheckoutFacade.CompleteCashSaleAsync(payment.CashTendered, payment.PaymentMethod);
        if (result.Success && result.Sale is not null)
        {
            completedSale = result.Sale;
            ShowStatus($"Venta #{result.ReceiptNumber} completada");
            showPaymentModal = false;
        }
        else
        {
            // Documented deviation: on failure the cart is intentionally NOT
            // cleared (the facade preserves it) so the cashier can retry. The
            // modal stays open and shows the server's reason — which names the
            // offending product/line — instead of closing behind a generic
            // "Bad Request" toast the cashier cannot act on
            // (bug-pos-scan-out-of-stock-silent-add).
            paymentFailure = new CheckoutPaymentModal.PaymentSubmissionFailure(
                $"Error en venta: {result.ErrorMessage ?? "Error desconocido"}");
        }
        if (result.CurrentShift is not null)
        {
            currentShift = result.CurrentShift;
            ShiftActionService.NotifyShiftChanged();
        }
    }

    private async Task ShowReceiptPreviewAsync()
    {
        if (CartState.Items.Count == 0) return;
        try
        {
            var result = await CheckoutFacade.GetReceiptPreviewAsync(new ReceiptPreviewContext(
                AuthState.User?.FullName ?? "Cajero",
                AuthState.StoreId is not null ? Guid.Parse(AuthState.StoreId) : null));

            if (!result.Success || result.Sale is null)
            {
                ShowStatus(result.ErrorMessage ?? "Error al generar la vista previa.", isError: true);
                return;
            }

            receiptPreviewSale = result.Sale;
            receiptPreviewPdf = result.PdfBytes;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to build receipt preview for the current sale");
            ShowStatus("No se pudo generar la vista previa del recibo", isError: true);
        }
    }

    private void CloseReceiptPreview()
    {
        receiptPreviewSale = null;
        receiptPreviewPdf = null;
    }

    private void ResetSale()
    {
        completedSale = null;
        statusMessage = null;
        statusIsError = false;
    }

    protected override async Task OnInitializedAsync()
    {
        CartState.OnChange += OnCartStateChanged;
        BarcodeScanService.BarcodeScanned += OnBarcodeScanned;
        ShiftActionService.OpenShiftRequested += ShowOpenShiftModal;
        ShiftActionService.PayInRequested += ShowPayInModal;
        ShiftActionService.PayOutRequested += ShowPayOutModal;
        ShiftActionService.CloseShiftRequested += OnCloseShiftRequested;
        // The quick-add hotkeys live in the POS layout, which owns no toast surface;
        // the cart refuses their out-of-stock add and the page renders the notice
        // (bug-pos-quick-add-bypasses-stock-gate). Same decoupled shape as
        // ShiftActionService.
        QuickAddService.OutOfStockRefused += OnQuickAddOutOfStockRefused;
        // Boot probe is authenticated-only (bug-unauthenticated-boot-probes-emit-
        // 401s-in-the-console): a cold unauthenticated boot lands here before
        // PosLayout's guard redirects to /login, and the authed current-shift call
        // could only ever answer 401 — console noise that masked real errors. With
        // no session the probe is skipped: the closed-shift gate renders immediately
        // and the POS UI (ProductSearch, whose boot fetches the authed categories
        // list) never mounts, so no doomed authed call fires at all. PosLayout
        // awaits IAuthState.InitializeAsync before rendering its body, so the flag
        // is settled here: an authenticated boot still probes exactly as before.
        if (AuthState.IsAuthenticated)
        {
            await LoadCurrentShift();
        }
    }

    private void OnCartStateChanged() => InvokeAsync(StateHasChanged);

    // Shift load-state channels (bug-misleading-failure-states): a load failure
    // (exception, or a QueryResult failure whose status is not the API's 404
    // "No open shift found") must never masquerade as the closed-shift gate —
    // the server shift may be open. shiftLoadFailed renders the honest
    // recoverable error with "Reintentar" instead; a 404 keeps currentShift
    // null and the gate legitimate.
    private bool shiftLoadFailed;

    private async Task LoadCurrentShift()
    {
        isLoadingShift = true;
        shiftLoadFailed = false;
        StateHasChanged();
        try
        {
            var result = await CheckoutFacade.GetCurrentShiftAsync();
            if (!result.IsError)
            {
                // issue #693: no open shift now arrives as 204 → a successful
                // null result, which lands on the open-shift gate.
                currentShift = result.Data;
            }
            else if (result.StatusCode == 404)
            {
                // Legacy "No open shift found" 404 (API before #693): still a
                // genuinely closed shift, so the open-shift gate is correct.
                currentShift = null;
            }
            else
            {
                currentShift = null;
                shiftLoadFailed = true;
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error loading current cash shift");
            currentShift = null;
            shiftLoadFailed = true;
        }
        finally
        {
            isLoadingShift = false;
        }
        await InvokeAsync(StateHasChanged);
    }

    private void ShowOpenShiftModal()
    {
        openShiftModal?.Show();
    }

    private async Task ShowCloseShiftScreen()
    {
        if (closeShiftScreen != null)
        {
            await closeShiftScreen.Show();
        }
    }

    private void ShowPayInModal()
    {
        cashMovementModal?.ShowPayIn();
    }

    private void ShowPayOutModal()
    {
        cashMovementModal?.ShowPayOut();
    }

    private async void OnCloseShiftRequested()
    {
        try
        {
            await ShowCloseShiftScreen();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to show close shift screen");
        }
    }

    private async void OnBarcodeScanned(object? sender, string barcode)
    {
        if (_isProcessingScan)
        {
            // Previously discarded with no feedback: the cashier's scan appeared
            // to do nothing. Surface a neutral notice; the scan is still not
            // queued (each accepted scan resolves exactly one cart mutation).
            Logger.LogInformation("Scan ignored while a previous scan is still processing");
            ShowInfoStatus("Escaneo omitido: se está procesando el escaneo anterior");
            await InvokeAsync(StateHasChanged);
            return;
        }

        _isProcessingScan = true;
        try
        {
            var result = await ProductService.GetProductByBarcodeAsync(barcode);
            if (result?.Data != null)
            {
                var product = result.Data;
                // Scanner adds bypass the search/entry-modal flow, so apply the
                // same available-stock gate here: an out-of-stock product must be
                // refused with the search path's visible notice instead of being
                // added silently and rejected only at checkout
                // (bug-pos-scan-out-of-stock-silent-add). Weight products are gated
                // before the modal opens, exactly like the search path blocks an
                // out-of-stock row before opening it.
                if (!CartState.HasAvailableStock(product))
                {
                    // The up-front refusal carries the barcode lookup's fresh stock, so
                    // converge the existing line's recorded snapshot before the notice
                    // (task-snapshot-refresh-upfront-paths): a stale-high snapshot would
                    // otherwise keep advertising a cap the server rejects. No line or a
                    // fresh snapshot makes this the pinned no-op.
                    await CartState.RefreshStockSnapshot(product);
                    ShowOutOfStockStatus();
                    await InvokeAsync(StateHasChanged);
                    return;
                }

                if (product.UnitType == "Weight")
                {
                    selectedProduct = product;
                    showAddModal = true;
                    await InvokeAsync(StateHasChanged);
                }
                else
                {
                    await CartState.AddItem(product, null, 1);
                }
            }
            else
            {
                ShowStatus($"Producto no encontrado: {barcode}", isError: true);
                await InvokeAsync(StateHasChanged);
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Barcode search failed for terminal scan");
            ShowStatus("Error al buscar el producto escaneado", isError: true);
            await InvokeAsync(StateHasChanged);
        }
        finally
        {
            _isProcessingScan = false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        CartState.OnChange -= OnCartStateChanged;
        BarcodeScanService.BarcodeScanned -= OnBarcodeScanned;
        ShiftActionService.OpenShiftRequested -= ShowOpenShiftModal;
        ShiftActionService.PayInRequested -= ShowPayInModal;
        ShiftActionService.PayOutRequested -= ShowPayOutModal;
        ShiftActionService.CloseShiftRequested -= OnCloseShiftRequested;
        QuickAddService.OutOfStockRefused -= OnQuickAddOutOfStockRefused;
    }
}
