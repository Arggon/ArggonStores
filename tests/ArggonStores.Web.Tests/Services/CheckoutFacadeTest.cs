using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Unit tests for <see cref="CheckoutFacade"/>: cash-sale call order, card
/// payment result flag, receipt preview delegation, and single sale-line mapping.
/// </summary>
public class CheckoutFacadeTest
{
    private readonly Mock<ICartState> _cartState = new();
    private readonly Mock<ISaleService> _saleService = new();
    private readonly Mock<ICashShiftService> _cashShiftService = new();
    private readonly Mock<IApiClient> _apiClient = new();
    private readonly CheckoutFacade _facade;

    public CheckoutFacadeTest()
    {
        _facade = new CheckoutFacade(
            _cartState.Object,
            _saleService.Object,
            _cashShiftService.Object,
            _apiClient.Object);
    }

    private void SetupCart(params CartItem[] items)
    {
        _cartState.Setup(c => c.Items).Returns(items.ToList());
        _cartState.Setup(c => c.GetTotal()).Returns(36.3m);
        _cartState.Setup(c => c.GetSubTotal()).Returns(30m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(6.3m);
    }

    private static QueryResult<CreateSaleResponse> SuccessfulSale() =>
        new(new CreateSaleResponse
        {
            Id = Guid.NewGuid(),
            ReceiptNumber = "0001-000123",
            PaymentMethod = "Cash",
            Items = [new SaleItemResponse { ProductId = Guid.NewGuid(), ProductName = "Test Product" }]
        }, false, false, null, false);

    [Fact]
    public async Task CompleteCashSaleAsync_Success_ClearsCartAndRefreshesShiftInOrder()
    {
        SetupCart(MakePosItem(qty: 3, stock: 0m, lineTotal: 30m));
        _saleService
            .Setup(s => s.CreateSaleAsync(It.IsAny<CreateSaleRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SuccessfulSale());
        _cashShiftService
            .Setup(s => s.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(new CashShiftResponse(), false, false, null, false));

        var result = await _facade.CompleteCashSaleAsync(50m, "Cash");

        Assert.True(result.Success);
        Assert.Equal("0001-000123", result.ReceiptNumber);
        Assert.NotNull(result.Sale);
        Assert.Equal("Completed", result.Sale!.Status);
        Assert.NotNull(result.CurrentShift);
        _saleService.Verify(s => s.CreateSaleAsync(It.IsAny<CreateSaleRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        _cartState.Verify(c => c.ClearCart(), Times.Once);
        _cashShiftService.Verify(s => s.GetCurrentShiftAsync(It.IsAny<CancellationToken>()), Times.Once);

        // Strict order: create sale → clear cart → refresh shift.
        var orderedCart = new Mock<ICartState>();
        var orderedSales = new Mock<ISaleService>();
        var orderedShifts = new Mock<ICashShiftService>();
        var sequence = new MockSequence();
        orderedSales.InSequence(sequence)
            .Setup(s => s.CreateSaleAsync(It.IsAny<CreateSaleRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SuccessfulSale());
        orderedCart.InSequence(sequence).Setup(c => c.ClearCart()).Returns(Task.CompletedTask);
        orderedCart.SetupGet(c => c.Items).Returns(new List<CartItem>());
        orderedShifts.InSequence(sequence)
            .Setup(s => s.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(new CashShiftResponse(), false, false, null, false));
        var orderedFacade = new CheckoutFacade(orderedCart.Object, orderedSales.Object, orderedShifts.Object, _apiClient.Object);

        await orderedFacade.CompleteCashSaleAsync(50m, "Cash");

        orderedSales.Verify(s => s.CreateSaleAsync(It.IsAny<CreateSaleRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        orderedCart.Verify(c => c.ClearCart(), Times.Once);
        orderedShifts.Verify(s => s.GetCurrentShiftAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CompleteCashSaleAsync_Failure_DoesNotClearCartOrRefreshShift()
    {
        SetupCart(MakePosItem(qty: 3, stock: 0m, lineTotal: 30m));
        _saleService
            .Setup(s => s.CreateSaleAsync(It.IsAny<CreateSaleRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CreateSaleResponse>(null, false, true, "stock error", false));

        var result = await _facade.CompleteCashSaleAsync(50m, "Cash");

        Assert.False(result.Success);
        Assert.Equal("stock error", result.ErrorMessage);
        _cartState.Verify(c => c.ClearCart(), Times.Never);
        _cashShiftService.Verify(s => s.GetCurrentShiftAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CompleteCashSaleAsync_BuildsSaleItemsViaSingleMapping()
    {
        var unitItem = MakePosItem(qty: 3, stock: 0m, lineTotal: 30m);
        // Legacy local pinned LineTotal at 30m regardless of weight — keep it identical (task-issue-36).
        var weightItem = MakePosItem(unitType: CartItem.UnitTypeWeight, weight: 1.75m, stock: 0m, lineTotal: 30m);
        SetupCart(unitItem, weightItem);
        CreateSaleRequest? captured = null;
        _saleService
            .Setup(s => s.CreateSaleAsync(It.IsAny<CreateSaleRequest>(), It.IsAny<CancellationToken>()))
            .Callback<CreateSaleRequest, CancellationToken>((r, _) => captured = r)
            .ReturnsAsync(SuccessfulSale());
        _cashShiftService
            .Setup(s => s.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(new CashShiftResponse(), false, false, null, false));

        await _facade.CompleteCashSaleAsync(50m, "Cash");

        Assert.NotNull(captured);
        Assert.Equal(2, captured!.Items.Count);
        var unitLine = captured.Items.Single(i => i.ProductId == unitItem.ProductId);
        var weightLine = captured.Items.Single(i => i.ProductId == weightItem.ProductId);
        Assert.Equal(3m, unitLine.Quantity);
        Assert.Equal(1.75m, weightLine.Quantity);
    }

    [Fact]
    public async Task ProcessCardPaymentAsync_Success_ReturnsResolveSubmitFlagAndMappedSale()
    {
        SetupCart(MakePosItem(qty: 3, stock: 0m, lineTotal: 30m));
        CardPaymentRequest? captured = null;
        _saleService
            .Setup(s => s.ProcessCardPaymentAsync(It.IsAny<CardPaymentRequest>(), It.IsAny<CancellationToken>()))
            .Callback<CardPaymentRequest, CancellationToken>((r, _) => captured = r)
            .ReturnsAsync(new QueryResult<CardPaymentResponse>(new CardPaymentResponse
            {
                Success = true,
                Sale = new SaleResponse { Id = Guid.NewGuid(), ReceiptNumber = "0001-000124" }
            }, false, false, null, false));

        var result = await _facade.ProcessCardPaymentAsync(new CardPaymentInput("tok", "visa", 1, null, "p@test.com"));

        Assert.True(result.Success);
        Assert.True(result.ShouldResolveSubmit);
        Assert.NotNull(result.Sale);
        Assert.Equal("Completed", result.Sale!.Status);
        Assert.Equal(36.3m, captured!.Amount);
        Assert.Single(captured.Items);
        Assert.Equal("tok", captured.Token);
        Assert.Equal("visa", captured.PaymentMethodId);
        // Regression guard: a successful card payment clears the cart exactly once
        // (pre-extraction behavior restored; see CheckoutFacade.ProcessCardPaymentAsync).
        _cartState.Verify(c => c.ClearCart(), Times.Once);
    }

    [Fact]
    public async Task ProcessCardPaymentAsync_Failure_FlagIndicatesNoResolve()
    {
        SetupCart(MakePosItem(qty: 3, stock: 0m, lineTotal: 30m));
        _saleService
            .Setup(s => s.ProcessCardPaymentAsync(It.IsAny<CardPaymentRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CardPaymentResponse>(new CardPaymentResponse
            {
                Success = false,
                ErrorMessage = "declined"
            }, false, false, null, false));

        var result = await _facade.ProcessCardPaymentAsync(new CardPaymentInput("tok", "visa", 1, null, null));

        Assert.False(result.Success);
        Assert.False(result.ShouldResolveSubmit);
        Assert.Equal("declined", result.ErrorMessage);
        _cartState.Verify(c => c.ClearCart(), Times.Never);
    }

    [Fact]
    public async Task GetReceiptPreviewAsync_DelegatesToApiClientAndBuildsPreviewSale()
    {
        var item = MakePosItem(qty: 3, stock: 0m, lineTotal: 30m);
        SetupCart(item);
        _apiClient
            .Setup(a => a.PostRawAsync("/api/sales/receipt-preview", It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new byte[] { 1, 2, 3 });
        var context = new ReceiptPreviewContext("Cajero Uno", Guid.NewGuid());

        var result = await _facade.GetReceiptPreviewAsync(context);

        Assert.True(result.Success);
        Assert.Equal(new byte[] { 1, 2, 3 }, result.PdfBytes);
        Assert.NotNull(result.Sale);
        Assert.Equal("PREVIEW", result.Sale!.ReceiptNumber);
        Assert.Equal("Cajero Uno", result.Sale.CashierName);
        Assert.Equal(context.StoreId, result.Sale.StoreId);
        Assert.Equal("Preview", result.Sale.Status);
        Assert.Single(result.Sale.Items);
        Assert.Equal(item.ProductId, result.Sale.Items[0].ProductId);
        _apiClient.Verify(
            a => a.PostRawAsync("/api/sales/receipt-preview", It.IsAny<CreateSaleRequest>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetReceiptPreviewAsync_EmptyPdf_ReturnsFailure()
    {
        SetupCart(MakePosItem(qty: 3, stock: 0m, lineTotal: 30m));
        _apiClient
            .Setup(a => a.PostRawAsync("/api/sales/receipt-preview", It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<byte>());

        var result = await _facade.GetReceiptPreviewAsync(new ReceiptPreviewContext("Cajero", null));

        Assert.False(result.Success);
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public async Task GetCurrentShiftAsync_DelegatesToCashShiftService()
    {
        var shiftResult = new QueryResult<CashShiftResponse>(new CashShiftResponse(), false, false, null, false);
        _cashShiftService
            .Setup(s => s.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(shiftResult);

        var result = await _facade.GetCurrentShiftAsync();

        Assert.Same(shiftResult, result);
    }

    [Fact]
    public async Task CompleteCashSaleAsync_SendsSelectedCustomer_AndResetsToConsumidorFinal()
    {
        SetupCart(MakePosItem(qty: 1, stock: 0m, lineTotal: 10m));
        CreateSaleRequest? sent = null;
        _saleService.Setup(s => s.CreateSaleAsync(It.IsAny<CreateSaleRequest>(), It.IsAny<CancellationToken>()))
            .Callback<CreateSaleRequest, CancellationToken>((r, _) => sent = r)
            .ReturnsAsync(SuccessfulSale());
        _cashShiftService.Setup(s => s.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<ArggonStores.Shared.CashShift.CashShiftResponse>(null, false, false, null, false));
        var state = new PosCustomerState();
        var customerId = Guid.NewGuid();
        state.Select(new ArggonStores.Shared.Customers.StoreCustomerLookupDto { Id = customerId, FullName = "Lucía" });
        var facade = new CheckoutFacade(_cartState.Object, _saleService.Object, _cashShiftService.Object, _apiClient.Object, state);

        var result = await facade.CompleteCashSaleAsync(10m, "Cash");

        Assert.True(result.Success);
        Assert.Equal(customerId, sent!.CustomerId);
        Assert.Null(state.Selected);
    }

    [Fact]
    public async Task CompleteCashSaleAsync_Failure_KeepsSelectedCustomer()
    {
        SetupCart(MakePosItem(qty: 1, stock: 0m, lineTotal: 10m));
        _saleService.Setup(s => s.CreateSaleAsync(It.IsAny<CreateSaleRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CreateSaleResponse>(null, true, false, "boom", false));
        var state = new PosCustomerState();
        state.Select(new ArggonStores.Shared.Customers.StoreCustomerLookupDto { Id = Guid.NewGuid(), FullName = "Lucía" });
        var facade = new CheckoutFacade(_cartState.Object, _saleService.Object, _cashShiftService.Object, _apiClient.Object, state);

        var result = await facade.CompleteCashSaleAsync(10m, "Cash");

        Assert.False(result.Success);
        Assert.NotNull(state.Selected);
    }
}
