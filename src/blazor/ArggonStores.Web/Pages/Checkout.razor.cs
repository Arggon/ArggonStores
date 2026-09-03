using Microsoft.AspNetCore.Components;
using ArggonStores.Web.Components;
using ArggonStores.Shared.CashShift;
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

    private string? statusMessage;
    private bool showWeightModal;
    private bool showUnitModal;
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

    private SaleResponse? receiptPreviewSale;
    private byte[]? receiptPreviewPdf;

    private bool cardPaymentEnabled;

    private void HandleUnitProduct(ProductDto product)
    {
        selectedProduct = product;
        showUnitModal = true;
    }

    private void HandleWeightProduct(ProductDto product)
    {
        selectedProduct = product;
        showWeightModal = true;
    }

    private async Task ConfirmWeight(decimal weight)
    {
        if (selectedProduct != null)
        {
            try
            {
                await CartState.AddItem(selectedProduct, weight);
            }
            catch (Exception ex)
            {
                await DispatchExceptionAsync(ex);
                return;
            }
        }
        showWeightModal = false;
        selectedProduct = null;
    }

    private async Task ConfirmUnit(int quantity)
    {
        if (selectedProduct != null)
        {
            try
            {
                await CartState.AddItem(selectedProduct, null, quantity);
            }
            catch (Exception ex)
            {
                await DispatchExceptionAsync(ex);
                return;
            }
        }
        showUnitModal = false;
        selectedProduct = null;
    }

    private async Task ShowPaymentOptions()
    {
        if (CartState.Items.Count == 0) return;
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
        statusMessage = $"Venta #{outcome.ReceiptNumber} completada (Tarjeta)";
        showCardPayment = false;
    }

    private void HandleCardPaymentFailure(string error)
    {
        statusMessage = $"Error en pago con tarjeta: {error}";
        showCardPayment = false;
    }

    private void HandleCardBrickError(string error)
    {
        statusMessage = $"Error: {error}";
    }

    private async Task CompleteSale((decimal CashTendered, string PaymentMethod) payment)
    {
        var result = await CheckoutFacade.CompleteCashSaleAsync(payment.CashTendered, payment.PaymentMethod);
        if (result.Success && result.Sale is not null)
        {
            completedSale = result.Sale;
            statusMessage = $"Venta #{result.ReceiptNumber} completada";
        }
        else
        {
            // Documented deviation: on failure the cart is intentionally NOT
            // cleared (the facade preserves it) so the cashier can retry.
            statusMessage = $"Error en venta: {result.ErrorMessage ?? "Error desconocido"}";
        }
        if (result.CurrentShift is not null)
        {
            currentShift = result.CurrentShift;
        }
        showPaymentModal = false;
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
                statusMessage = result.ErrorMessage ?? "Error al generar la vista previa.";
                return;
            }

            receiptPreviewSale = result.Sale;
            receiptPreviewPdf = result.PdfBytes;
        }
        catch (Exception ex)
        {
            statusMessage = $"Error: {ex.Message}";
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
    }

    protected override async Task OnInitializedAsync()
    {
        CartState.OnChange += OnCartStateChanged;
        BarcodeScanService.BarcodeScanned += OnBarcodeScanned;
        await LoadCurrentShift();
    }

    private void OnCartStateChanged() => InvokeAsync(StateHasChanged);

    private async Task LoadCurrentShift()
    {
        isLoadingShift = true;
        StateHasChanged();
        try
        {
            var result = await CheckoutFacade.GetCurrentShiftAsync();
            if (!result.IsError)
            {
                currentShift = result.Data;
            }
            else
            {
                currentShift = null;
            }
        }
        catch
        {
            currentShift = null;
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

    private async void OnBarcodeScanned(object? sender, string barcode)
    {
        if (_isProcessingScan)
        {
            return;
        }

        _isProcessingScan = true;
        try
        {
            var result = await ProductService.GetProductByBarcodeAsync(barcode);
            if (result?.Data != null)
            {
                var product = result.Data;
                if (product.UnitType == "Weight")
                {
                    selectedProduct = product;
                    showWeightModal = true;
                    await InvokeAsync(StateHasChanged);
                }
                else
                {
                    await CartState.AddItem(product, null, 1);
                }
            }
            else
            {
                statusMessage = $"Producto no encontrado: {barcode}";
                await InvokeAsync(StateHasChanged);
            }
        }
        catch (Exception ex)
        {
            statusMessage = $"Error al buscar producto: {ex.Message}";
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
    }
}
