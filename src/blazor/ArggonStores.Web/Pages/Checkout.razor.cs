using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using ArggonStores.Web.Components;
using ArggonStores.Shared.CashShift;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Sales;
using ArggonStores.Shared.Payment;

namespace ArggonStores.Web.Pages;

// Partial class generated from Checkout.razor
public partial class Checkout
{
    [Inject]
    private ICartState CartState { get; set; } = default!;

    [Inject]
    private ISaleService SaleService { get; set; } = default!;

    [Inject]
    private IAuthState AuthState { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IPaymentPreferenceService PaymentPreferenceService { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    [Inject]
    private IProductService ProductService { get; set; } = default!;

    [Inject]
    private IBarcodeScanService BarcodeScanService { get; set; } = default!;

    [Inject]
    private IApiClient ApiClient { get; set; } = default!;

    [Inject]
    private CashShiftService CashShiftService { get; set; } = default!;

    [Inject]
    private IDateTimeZoneService DateTimeZone { get; set; } = default!;

    private string? statusMessage;
    private bool showWeightModal;
    private bool showUnitModal;
    private bool showPaymentModal;
    private bool cardPaymentInProgress;
    private bool isLoadingShift;
    private bool _isProcessingScan;
    private ProductDto? selectedProduct;
    private SaleResponse? completedSale;
    private CashShiftResponse? currentShift;
    private OpenShiftModal? openShiftModal;
    private CloseShiftScreen? closeShiftScreen;
    private CashMovementModal? cashMovementModal;

    private SaleResponse? receiptPreviewSale;
    private byte[]? receiptPreviewPdf;

    private TimeZoneInfo? displayZone;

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

    private bool cardPaymentEnabled;

    private async Task ShowPaymentOptions()
    {
        if (CartState.Items.Count == 0) return;
        try
        {
            var config = await PaymentPreferenceService.GetMercadoPagoConfigAsync();
            cardPaymentEnabled = config.Enabled;
        }
        catch
        {
            cardPaymentEnabled = false;
        }
        showPaymentModal = true;
    }

    private void HandleBrickReady()
    {
        // Brick is ready - could show success notification
    }

    private async Task HandleCardPaymentSubmit(MercadoPagoPaymentBrick.PaymentSubmitResult result)
    {
        if (cardPaymentInProgress) return;

        cardPaymentInProgress = true;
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

            var externalId = Guid.NewGuid();
            var cardRequest = new CardPaymentRequest
            {
                Token = token ?? string.Empty,
                PaymentMethodId = paymentMethodId ?? "card",
                Installments = installments,
                IssuerId = issuerId,
                PayerEmail = payerEmail,
                Amount = CartState.GetTotal(),
                ExternalId = externalId,
                Items = CartState.Items.Select(i => new SaleItemRequest
                {
                    ProductId = i.ProductId,
                    Quantity = i.UnitType == "Weight" ? (i.Weight ?? 1) : i.Quantity
                }).ToList()
            };

            var resultData = await SaleService.ProcessCardPaymentAsync(cardRequest);

            if (resultData.Data is { Success: true, Sale: not null } cardResult)
            {
                var response = cardResult.Sale;
                completedSale = new SaleResponse
                {
                    Id = response.Id,
                    ExternalId = response.ExternalId,
                    ReceiptNumber = response.ReceiptNumber,
                    CashierName = response.CashierName,
                    SubTotal = response.SubTotal,
                    TaxTotal = response.TaxTotal,
                    Total = response.Total,
                    CashTendered = response.CashTendered,
                    ChangeGiven = response.ChangeGiven,
                    CreatedAt = response.CreatedAt,
                    Items = response.Items.Select(i => new SaleItemResponse
                    {
                        ProductId = i.ProductId,
                        ProductName = i.ProductName,
                        Barcode = i.Barcode,
                        UnitPrice = i.UnitPrice,
                        Quantity = i.Quantity,
                        Weight = i.Weight,
                        TaxRate = i.TaxRate,
                        LineTotal = i.LineTotal
                    }).ToList(),
                    Status = "Completed",
                    PaymentMethod = response.PaymentMethod,
                    StoreId = response.StoreId
                };
                statusMessage = $"Venta #{response.ReceiptNumber} completada (Tarjeta)";
                await CartState.ClearCart();
                showPaymentModal = false;
                await JSRuntime.InvokeVoidAsync("MercadoPagoInterop.resolveSubmit", true);
            }
            else
            {
                var errorMsg = resultData.Data?.ErrorMessage ?? resultData.Error ?? "Error desconocido";
                statusMessage = $"Error en pago con tarjeta: {errorMsg}";
                showPaymentModal = false;
                await JSRuntime.InvokeVoidAsync("MercadoPagoInterop.resolveSubmit", false);
            }
        }
        catch (Exception ex)
        {
            statusMessage = $"Error en pago con tarjeta: {ex.Message}";
            try { await JSRuntime.InvokeVoidAsync("MercadoPagoInterop.resolveSubmit", false); } catch { }
        }
        finally
        {
            cardPaymentInProgress = false;
        }
    }

    private void HandleCardPaymentError(string error)
    {
        statusMessage = $"Error: {error}";
    }

    private async Task CompleteSale((decimal CashTendered, string PaymentMethod) payment)
    {
        try
        {
            var request = new CreateSaleRequest
            {
                ExternalId = Guid.NewGuid(),
                CashTendered = payment.CashTendered,
                PaymentMethod = payment.PaymentMethod,
                Items = CartState.Items.Select(i => new SaleItemRequest
                {
                    ProductId = i.ProductId,
                    Quantity = i.UnitType == "Weight" ? (i.Weight ?? 1) : i.Quantity
                }).ToList()
            };

            var saleResult = await SaleService.CreateSaleAsync(request);
            if (saleResult.Data != null)
            {
                var response = saleResult.Data;
                completedSale = new SaleResponse
                {
                    Id = response.Id,
                    ExternalId = response.ExternalId,
                    ReceiptNumber = response.ReceiptNumber,
                    CashierName = response.CashierName,
                    SubTotal = response.SubTotal,
                    TaxTotal = response.TaxTotal,
                    Total = response.Total,
                    CashTendered = response.CashTendered,
                    ChangeGiven = response.ChangeGiven,
                    CreatedAt = response.CreatedAt,
                    Items = response.Items.Select(i => new SaleItemResponse
                    {
                        ProductId = i.ProductId,
                        ProductName = i.ProductName,
                        Barcode = i.Barcode,
                        UnitPrice = i.UnitPrice,
                        Quantity = i.Quantity,
                        Weight = i.Weight,
                        TaxRate = i.TaxRate,
                        LineTotal = i.LineTotal
                    }).ToList(),
                    Status = "Completed",
                    PaymentMethod = response.PaymentMethod,
                    StoreId = response.StoreId
                };
                statusMessage = $"Venta #{response.ReceiptNumber} completada";
            }
            else
            {
                statusMessage = $"Error en venta: {saleResult.Error ?? "Error desconocido"}";
            }
            await CartState.ClearCart();
            showPaymentModal = false;
            await LoadCurrentShift();
        }
        catch
        {
            throw;
        }
    }

    private async Task ShowReceiptPreviewAsync()
    {
        if (CartState.Items.Count == 0) return;
        try
        {
            var request = new CreateSaleRequest
            {
                ExternalId = Guid.NewGuid(),
                CashTendered = 0,
                PaymentMethod = "preview",
                Items = CartState.Items.Select(i => new SaleItemRequest
                {
                    ProductId = i.ProductId,
                    Quantity = i.UnitType == "Weight" ? (i.Weight ?? 1) : i.Quantity
                }).ToList()
            };

            var pdfBytes = await ApiClient.PostRawAsync("/api/sales/receipt-preview", request);
            if (pdfBytes.Length == 0)
            {
                statusMessage = "Error al generar la vista previa.";
                return;
            }

            Guid? storeId = AuthState.StoreId is not null ? Guid.Parse(AuthState.StoreId) : null;
            receiptPreviewSale = new SaleResponse
            {
                Id = Guid.Empty,
                StoreId = storeId,
                ReceiptNumber = "PREVIEW",
                CashierName = AuthState.User?.FullName ?? "Cajero",
                SubTotal = CartState.GetSubTotal(),
                TaxTotal = CartState.GetTaxTotal(),
                Total = CartState.GetTotal(),
                CashTendered = 0,
                ChangeGiven = 0,
                CreatedAt = DateTime.UtcNow,
                Status = "Preview",
                PaymentMethod = "preview",
                Items = CartState.Items.Select(i => new SaleItemResponse
                {
                    ProductId = i.ProductId,
                    ProductName = i.ProductName,
                    Barcode = i.Barcode ?? string.Empty,
                    UnitPrice = i.UnitPrice,
                    Quantity = i.UnitType == "Weight" ? (i.Weight ?? 1) : i.Quantity,
                    Weight = i.Weight,
                    TaxRate = i.TaxRate,
                    LineTotal = i.LineTotal
                }).ToList()
            };
            receiptPreviewPdf = pdfBytes;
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
        await ResolveDisplayZoneAsync();
        await LoadCurrentShift();
    }

    private void OnCartStateChanged() => InvokeAsync(StateHasChanged);

    private async Task ResolveDisplayZoneAsync()
    {
        try
        {
            var storeId = Guid.TryParse(AuthState.StoreId, out var parsed) ? parsed : Guid.Empty;
            displayZone = await DateTimeZone.GetTargetZoneAsync(storeId);
        }
        catch
        {
            // Zone resolution failure: Format falls back to the service default (UTC).
        }
    }

    private string FormatOpenedAt(DateTime openedAt)
        => DateTimeZone.Format(ToUtc(openedAt), DateTimeFormats.TimeOnly, displayZone);

    private static DateTimeOffset ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Local => new DateTimeOffset(value.ToUniversalTime()),
        DateTimeKind.Utc => new DateTimeOffset(value, TimeSpan.Zero),
        _ => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)),
    };

    private async Task LoadCurrentShift()
    {
        isLoadingShift = true;
        StateHasChanged();
        try
        {
            var result = await CashShiftService.GetCurrentShiftAsync();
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
