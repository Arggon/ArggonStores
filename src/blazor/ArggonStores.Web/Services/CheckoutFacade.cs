using ArggonStores.Shared.CashShift;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Sales;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// Checkout orchestration for the POS page. Single source of sale-line mapping
/// for cash sales, card payments, and receipt previews. Delegates persistence
/// to <see cref="ISaleService"/> (which owns cache invalidation and stock
/// broadcast) and never invalidates caches or broadcasts itself.
/// </summary>
public class CheckoutFacade : ICheckoutFacade
{
    private readonly ICartState cartState;
    private readonly ISaleService saleService;
    private readonly ICashShiftService cashShiftService;
    private readonly IApiClient apiClient;
    private readonly IPosCustomerState? customerState;

    public CheckoutFacade(ICartState cartState, ISaleService saleService, ICashShiftService cashShiftService, IApiClient apiClient, IPosCustomerState? customerState = null)
    {
        this.customerState = customerState;
        this.cartState = cartState;
        this.saleService = saleService;
        this.cashShiftService = cashShiftService;
        this.apiClient = apiClient;
    }

    /// <inheritdoc />
    public async Task<CheckoutSaleResult> CompleteCashSaleAsync(decimal cashTendered, string paymentMethod, CancellationToken ct = default)
    {
        var request = new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = cashTendered,
            PaymentMethod = paymentMethod,
            CustomerId = customerState?.Selected?.Id,
            Items = MapSaleItems(cartState.Items)
        };

        var saleResult = await saleService.CreateSaleAsync(request, ct);
        if (saleResult.Data is null)
        {
            return new CheckoutSaleResult
            {
                Success = false,
                ErrorMessage = saleResult.Error ?? "Error desconocido"
            };
        }

        // Clear the cart and refresh the shift only after a successful sale.
        await cartState.ClearCart();
        customerState?.Reset();
        var shiftResult = await cashShiftService.GetCurrentShiftAsync(ct);

        return new CheckoutSaleResult
        {
            Success = true,
            Sale = MapSaleResponse(saleResult.Data),
            ReceiptNumber = saleResult.Data.ReceiptNumber,
            CurrentShift = shiftResult.IsError ? null : shiftResult.Data
        };
    }

    /// <inheritdoc />
    public async Task<CardPaymentResult> ProcessCardPaymentAsync(CardPaymentInput input, CancellationToken ct = default)
    {
        var request = new CardPaymentRequest
        {
            Token = input.Token,
            PaymentMethodId = input.PaymentMethodId,
            Installments = input.Installments,
            IssuerId = input.IssuerId,
            PayerEmail = input.PayerEmail,
            Amount = cartState.GetTotal(),
            ExternalId = Guid.NewGuid(),
            CustomerId = customerState?.Selected?.Id,
            Items = MapSaleItems(cartState.Items)
        };

        var result = await saleService.ProcessCardPaymentAsync(request, ct);
        if (result.Data is { Success: true, Sale: not null } cardResult)
        {
            // Clear the cart only after a successful payment (mirrors CompleteCashSaleAsync).
            await cartState.ClearCart();
            customerState?.Reset();
            return new CardPaymentResult
            {
                Success = true,
                ShouldResolveSubmit = true,
                Sale = MapCardSaleResponse(cardResult.Sale),
                ReceiptNumber = cardResult.Sale.ReceiptNumber
            };
        }

        return new CardPaymentResult
        {
            Success = false,
            ShouldResolveSubmit = false,
            ErrorMessage = result.Data?.ErrorMessage ?? result.Error ?? "Error desconocido"
        };
    }

    /// <inheritdoc />
    public async Task<ReceiptPreviewResult> GetReceiptPreviewAsync(ReceiptPreviewContext context, CancellationToken ct = default)
    {
        var request = new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 0,
            PaymentMethod = "preview",
            Items = MapSaleItems(cartState.Items)
        };

        var pdfBytes = await apiClient.PostRawAsync("/api/sales/receipt-preview", request, ct);
        if (pdfBytes.Length == 0)
        {
            return new ReceiptPreviewResult { Success = false, ErrorMessage = "Error al generar la vista previa." };
        }

        var sale = new SaleResponse
        {
            Id = Guid.Empty,
            StoreId = context.StoreId,
            ReceiptNumber = "PREVIEW",
            CashierName = context.CashierName,
            SubTotal = cartState.GetSubTotal(),
            TaxTotal = cartState.GetTaxTotal(),
            Total = cartState.GetTotal(),
            CashTendered = 0,
            ChangeGiven = 0,
            CreatedAt = DateTimeOffset.UtcNow,
            Status = "Preview",
            PaymentMethod = "preview",
            Items = cartState.Items.Select(MapPreviewItem).ToList()
        };

        return new ReceiptPreviewResult { Success = true, Sale = sale, PdfBytes = pdfBytes };
    }

    /// <inheritdoc />
    public Task<QueryResult<CashShiftResponse>> GetCurrentShiftAsync(CancellationToken ct = default)
        => cashShiftService.GetCurrentShiftAsync(ct);

    /// <summary>Single source of sale-line request mapping for all checkout operations.</summary>
    private static List<SaleItemRequest> MapSaleItems(IReadOnlyList<CartItem> items)
        => items.Select(i => new SaleItemRequest
        {
            ProductId = i.ProductId,
            Quantity = CartQuantityMath.SaleQuantity(i)
        }).ToList();

    private static SaleResponse MapSaleResponse(CreateSaleResponse response) => new()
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

    private static SaleResponse MapCardSaleResponse(SaleResponse response) => new()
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

    private static SaleItemResponse MapPreviewItem(CartItem i) => new()
    {
        ProductId = i.ProductId,
        ProductName = i.ProductName,
        Barcode = i.Barcode ?? string.Empty,
        UnitPrice = i.UnitPrice,
        Quantity = CartQuantityMath.SaleQuantity(i),
        Weight = i.Weight,
        TaxRate = i.TaxRate,
        LineTotal = i.LineTotal
    };
}
