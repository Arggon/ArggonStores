using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Components;
using ArggonStores.Web.Components;
using ArggonStores.Shared.CashShift;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Pages;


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



    [Inject]
    private IPosQuickAddService QuickAddService { get; set; } = default!;

    private string? statusMessage;
    private bool statusIsError;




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



    private CheckoutPaymentModal.PaymentSubmissionFailure? paymentFailure;

    private SaleResponse? receiptPreviewSale;
    private byte[]? receiptPreviewPdf;

    private bool cardPaymentEnabled;





    private void HandleAddItem(ProductDto product)
    {
        selectedProduct = product;
        showAddModal = true;
    }






    private async Task HandleOutOfStockRow(ProductDto product)
        => await CartState.RefreshStockSnapshot(product);

    private async Task ConfirmAdd(decimal quantity)
    {
        if (selectedProduct != null)
        {


            var isWeightProduct = selectedProduct.UnitType == "Weight";
            try
            {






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




    private void ShowOutOfStockStatus() => ShowStatus("Producto sin stock", isError: true);




    private void OnQuickAddOutOfStockRefused()
    {
        ShowOutOfStockStatus();
        _ = InvokeAsync(StateHasChanged);
    }

    private async Task ShowPaymentOptions()
    {
        if (CartState.Items.Count == 0) return;


        paymentFailure = null;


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




        QuickAddService.OutOfStockRefused += OnQuickAddOutOfStockRefused;









        if (AuthState.IsAuthenticated)
        {
            await LoadCurrentShift();
        }
    }

    private void OnCartStateChanged() => InvokeAsync(StateHasChanged);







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


                currentShift = result.Data;
            }
            else if (result.StatusCode == 404)
            {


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







                if (!CartState.HasAvailableStock(product))
                {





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
