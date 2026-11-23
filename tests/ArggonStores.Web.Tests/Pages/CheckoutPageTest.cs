using System.Globalization;
using System.Reflection;
using ArggonStores.Web.Components.ErrorHandling;
using ArggonStores.Web.Layouts;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Tests.Common;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Tests.Pages;

public class CheckoutPageTest : BunitContext
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private const string FormattedBuenosAires = "00:00";
    private static readonly DateTime ShiftOpenedAtUtc =
        new(2026, 8, 1, 3, 0, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IDateTimeZoneService> _dateTimeZoneService = new();
    private readonly Mock<ICartState> _cartState = new();
    private readonly Mock<IBarcodeScanService> _barcodeScanService = new();
    private readonly Mock<IPosQuickAddService> _quickAddService;
    private readonly Mock<ICheckoutFacade> _checkoutFacade = new();
    private readonly Guid _storeId = Guid.NewGuid();

    public CheckoutPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;




        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.IsAuthenticated).Returns(true);
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);

        _cartState.SetupGet(x => x.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(x => x.GetSubTotal()).Returns(0m);
        _cartState.Setup(x => x.GetTaxTotal()).Returns(0m);
        _cartState.Setup(x => x.AreTaxesEnabled).Returns(true); _cartState.Setup(x => x.GetTaxTotal()).Returns(0m);
        _cartState.Setup(x => x.GetTotal()).Returns(0m);


        _cartState.Setup(x => x.HasAvailableStock(It.IsAny<ProductDto>())).Returns(true);
        Services.AddSingleton(_cartState.Object);

        _checkoutFacade
            .Setup(f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(
                new CashShiftResponse { OpenedAt = ShiftOpenedAtUtc, Status = "Open" },
                false, false, null, false));
        Services.AddSingleton(_checkoutFacade.Object);
        Services.AddSingleton(new Mock<ISaleService>().Object);
        Services.AddSingleton(new Mock<IPaymentPreferenceService>().Object);
        Services.AddSingleton(new Mock<IProductService>().Object);
        Services.AddSingleton(new Mock<ICategoryService>().Object);
        Services.AddSingleton(_barcodeScanService.Object);

        var access = new Mock<IStoreAccessState>();
        access.SetupGet(x => x.Loaded).Returns(true);
        access.SetupGet(x => x.SubscriptionsEnabled).Returns(true);
        access.SetupGet(x => x.Status).Returns("Active");
        access.SetupGet(x => x.CanCreatePosSale).Returns(true);
        access.SetupGet(x => x.CanBrowseStorefront).Returns(true);
        access.SetupGet(x => x.CanMutateCatalog).Returns(true);
        access.SetupGet(x => x.CanUseBilling).Returns(true);
        access.SetupGet(x => x.CanExport).Returns(true);
        access.SetupGet(x => x.ShowAccessBanner).Returns(false);
        access.SetupGet(x => x.BannerText).Returns("");
        access.SetupGet(x => x.BannerIcon).Returns("info");
        access.SetupGet(x => x.BannerSeverity).Returns("warning");
        access.SetupGet(x => x.BannerRole).Returns("status");
        access.SetupGet(x => x.BillingCtaHref).Returns("/inventory/subscription");
        access.SetupGet(x => x.BillingCtaLabel).Returns("Ir a Facturación");
        access.Setup(x => x.EnsureLoadedAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Services.AddSingleton(access.Object);
        Services.AddSingleton(new Mock<IApiClient>().Object);

        Services.AddSingleton(new Mock<ICashShiftService>().Object);
        Services.AddSingleton(new Mock<IReceiptPrintService>().Object);
        Services.AddSingleton(new Mock<IStoreCrudService>().Object);
        Services.AddSingleton<IPosCustomerState>(new PosCustomerState());
        Services.AddSingleton(new Mock<IStoreCustomerService>().Object);
        Services.AddSingleton(new Mock<IStorefrontService>().Object);

        var shortcuts = new Mock<IKeyboardShortcutService>();
        shortcuts
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        Services.AddSingleton(shortcuts.Object);

        Services.AddSingleton(_dateTimeZoneService.Object);
        Services.AddSingleton(new Mock<IShiftActionService>().Object);




        Services.AddSingleton(new Mock<IOrderService>().Object);
        Services.AddSingleton(new Mock<ISaleService>().Object);
        Services.AddSingleton(new Mock<IOrdersHubClient>().Object);
        var pendingOrdersPoller = new Mock<IPendingOrdersPoller>();
        pendingOrdersPoller.Setup(p => p.RefreshAsync()).ReturnsAsync(true);
        pendingOrdersPoller.Setup(p => p.GetPending()).Returns(new List<EcommerceOrderDto>());
        Services.AddSingleton(pendingOrdersPoller.Object);



        _quickAddService = new Mock<IPosQuickAddService>();
        Services.AddSingleton(_quickAddService.Object);

        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuenosAires);
        _dateTimeZoneService
            .Setup(s => s.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo>()))
            .Returns<DateTimeOffset, string?, TimeZoneInfo?>((utc, format, zone) =>
                (zone is null ? utc : TimeZoneInfo.ConvertTime(utc, zone))
                    .ToString(format ?? DateTimeFormats.TimeOnly, CultureInfo.InvariantCulture));

    }

    [Fact]
    public void ResolvesTargetZone_WithCurrentStoreId()
    {
        var cut = Render<Checkout>();

        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }








    [Fact]
    public void UnauthenticatedBoot_SkipsShiftProbe_RendersClosedShiftGate_AndMountsNoPosSurface()
    {
        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.IsAuthenticated).Returns(false);
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);

        var cut = Render<Checkout>();

        _checkoutFacade.Verify(
            f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()),
            Times.Never);
        cut.WaitForAssertion(() => Assert.Contains("Abrí tu turno", cut.Markup));
        Assert.Empty(cut.FindComponents<ProductSearch>());
    }



    [Fact]
    public void AuthenticatedBoot_StillProbesCurrentShift_ExactlyOnce()
    {
        var cut = Render<Checkout>();

        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        _checkoutFacade.Verify(
            f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void ShiftHeader_RendersConvertedFormattedOpenedAt_NotRawUtc()
    {
        var cut = Render<Checkout>();

        cut.WaitForAssertion(() => Assert.Contains(FormattedBuenosAires, cut.Markup));

        Assert.DoesNotContain("03:00", cut.Markup);
        Assert.DoesNotContain("+00:00", cut.Markup);
    }

    [Fact]
    public void FormatOpenedAt_UsesTimeOnlyPattern_WithResolvedZone()
    {
        var cut = Render<Checkout>();

        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.Format(
                It.Is<DateTimeOffset>(dto => dto.Offset == TimeSpan.Zero && dto.Hour == 3),
                DateTimeFormats.TimeOnly,
                BuenosAires),
            Times.Once);
    }

    [Fact]
    public void Page_Injects_Exactly_Six_Services()
    {









        var injections = typeof(Checkout)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(p => p.GetCustomAttributes(typeof(InjectAttribute), true).Any())
            .Select(p => p.PropertyType.Name)
            .OrderBy(n => n)
            .ToList();

        Assert.Equal(8, injections.Count);
        Assert.Equal(
            new[] { nameof(IBarcodeScanService), nameof(ICartState), nameof(ICheckoutFacade), nameof(IAuthState), nameof(IProductService), "ILogger`1", nameof(IPosQuickAddService), nameof(IShiftActionService) }.OrderBy(n => n),
            injections);
    }

    [Theory]
    [InlineData("America/Argentina/Buenos_Aires", "00:00")]
    [InlineData("UTC", "03:00")]
    public void Renders_OpenedAtInResolvedZone(string zoneId, string expected)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(zone);

        var cut = Render<Checkout>();

        cut.WaitForAssertion(() => Assert.Contains(expected, cut.Markup));
    }







    private static ProductDto UnitProduct() => new()
    {
        Id = Guid.NewGuid(),
        Name = "Unidad de prueba",
        UnitType = "Unit",
        Price = 5m,
        Stock = 10
    };

    private async Task<IRenderedComponent<PosAddItemModal>> OpenUnitModalAsync(IRenderedComponent<Checkout> cut, ProductDto product)
    {
        var search = cut.FindComponent<ProductSearch>();
        await Renderer.Dispatcher.InvokeAsync(() => search.Instance.OnProductSelect.InvokeAsync(product));
        return cut.FindComponent<PosAddItemModal>();
    }

    [Fact]
    public async Task ConfirmAdd_UnitProduct_AwaitsAddItem_AddsLineAndClosesModal()
    {
        var product = UnitProduct();
        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        var modal = await OpenUnitModalAsync(cut, product);
        Assert.True(modal.Instance.Show);

        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnConfirm.InvokeAsync(2));

        _cartState.Verify(x => x.AddItem(product, null, 2), Times.Once);
        Assert.False(cut.FindComponent<PosAddItemModal>().Instance.Show);
    }

    private static ProductDto WeightProduct() => new()
    {
        Id = Guid.NewGuid(),
        Name = "Peso de prueba",
        UnitType = "Weight",
        Price = 10m,
        Stock = 5
    };

    private async Task<IRenderedComponent<PosAddItemModal>> OpenWeightModalAsync(IRenderedComponent<Checkout> cut, ProductDto product)
    {
        var search = cut.FindComponent<ProductSearch>();
        await Renderer.Dispatcher.InvokeAsync(() => search.Instance.OnWeightRequired.InvokeAsync(product));
        return cut.FindComponent<PosAddItemModal>();
    }






    private IRenderedComponent<PosLayout> RenderPosLayoutWithCheckout()
    {
        Services.AddLogging();
        var layout = Render<PosLayout>(parameters => parameters.Add(
            p => p.Body,
            builder =>
            {
                builder.OpenComponent<Checkout>(0);
                builder.CloseComponent();
            }));


        layout.WaitForAssertion(() => Assert.Contains("Turno abierto", layout.Markup));
        return layout;
    }



    private static Exception? BoundaryException(IRenderedComponent<LoggingErrorBoundary> boundary) =>
        (Exception?)typeof(Microsoft.AspNetCore.Components.ErrorBoundaryBase)
            .GetProperty("CurrentException", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(boundary.Instance);

    [Fact]
    public async Task ConfirmAdd_WeightProduct_AwaitsAddItem_AddsLineAndClosesModal()
    {
        var product = WeightProduct();
        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        var modal = await OpenWeightModalAsync(cut, product);
        Assert.True(modal.Instance.Show);

        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnConfirm.InvokeAsync(1.5m));

        _cartState.Verify(x => x.AddItem(product, 1.5m, 1), Times.Once);
        Assert.False(cut.FindComponent<PosAddItemModal>().Instance.Show);
    }

    [Fact]
    public async Task ConfirmAdd_WeightProduct_AddItemFault_SurfacesToVisitor()
    {
        var failure = new InvalidOperationException("weight add failed");
        _cartState
            .Setup(x => x.AddItem(It.IsAny<ProductDto>(), It.IsAny<decimal?>(), It.IsAny<int>()))
            .ThrowsAsync(failure);
        var product = WeightProduct();
        var layout = RenderPosLayoutWithCheckout();
        var cut = layout.FindComponent<Checkout>();

        var modal = await OpenWeightModalAsync(cut, product);
        Assert.True(modal.Instance.Show);



        var modalInstance = modal.Instance;

        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnConfirm.InvokeAsync(1.5m));

        _cartState.Verify(x => x.AddItem(product, 1.5m, 1), Times.Once);



        var boundary = layout.FindComponent<LoggingErrorBoundary>();
        Assert.Same(failure, BoundaryException(boundary));
        layout.WaitForAssertion(() => Assert.Contains("Ocurrió un error inesperado", layout.Markup));



        Assert.True(modalInstance.Show);
    }

    [Fact]
    public async Task ConfirmAdd_UnitProduct_AddItemFault_SurfacesThroughComponentErrorPath()
    {
        var failure = new InvalidOperationException("cart add failed");
        _cartState
            .Setup(x => x.AddItem(It.IsAny<ProductDto>(), It.IsAny<decimal?>(), It.IsAny<int>()))
            .ThrowsAsync(failure);
        var product = UnitProduct();
        var layout = RenderPosLayoutWithCheckout();
        var cut = layout.FindComponent<Checkout>();

        var modal = await OpenUnitModalAsync(cut, product);
        Assert.True(modal.Instance.Show);



        var modalInstance = modal.Instance;

        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnConfirm.InvokeAsync(2));

        _cartState.Verify(x => x.AddItem(product, null, 2), Times.Once);



        var boundary = layout.FindComponent<LoggingErrorBoundary>();
        Assert.Same(failure, BoundaryException(boundary));
        layout.WaitForAssertion(() => Assert.Contains("Ocurrió un error inesperado", layout.Markup));



        Assert.True(modalInstance.Show);
    }






    [Fact]
    public async Task CompleteSale_Failure_KeepsPaymentModalOpen_AndShowsReason()
    {
        _cartState.SetupGet(x => x.Items).Returns(new List<CartItem>
        {
            new()
            {
                ProductId = Guid.NewGuid(),
                ProductName = "Apple Juice 1L",
                UnitType = CartItem.UnitTypeUnit,
                Quantity = 1,
                UnitPrice = 2m,
                Stock = 0m
            }
        }.AsReadOnly());
        var facade = new Mock<ICheckoutFacade>();
        facade
            .Setup(f => f.CompleteCashSaleAsync(It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutSaleResult
            {
                Success = false,
                ErrorMessage = "Insufficient stock for product Apple Juice 1L."
            });
        facade
            .Setup(f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(
                new CashShiftResponse { OpenedAt = ShiftOpenedAtUtc, Status = "Open" },
                false, false, null, false));
        Services.AddSingleton(facade.Object);

        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));


        cut.Find("#pos-pay-now").Click();
        cut.WaitForAssertion(() => Assert.True(cut.FindComponent<CheckoutPaymentModal>().Instance.Show));
        cut.FindComponent<CheckoutPaymentModal>().FindAll("button")
            .First(b => b.TextContent.Contains("Efectivo")).Click();

        var modal = cut.FindComponent<CheckoutPaymentModal>();
        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnComplete.InvokeAsync((10m, "Cash")));

        facade.Verify(f => f.CompleteCashSaleAsync(10m, "Cash", It.IsAny<CancellationToken>()), Times.Once);
        _cartState.Verify(x => x.ClearCart(), Times.Never);
        cut.WaitForAssertion(() => Assert.Contains("Insufficient stock for product Apple Juice 1L.", cut.Markup));


        Assert.True(cut.FindComponent<CheckoutPaymentModal>().Instance.Show);
        Assert.DoesNotContain("Venta #", cut.Markup);
    }





    [Fact]
    public void QuickAdd_OutOfStockRefusal_ShowsStockNotice_ExactlyOnce()
    {
        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        _quickAddService.Raise(s => s.OutOfStockRefused += null);

        cut.WaitForAssertion(() => Assert.Contains("Producto sin stock", cut.Markup));
        Assert.Single(cut.FindAll("div[role=alert]"), n => n.TextContent.Contains("Producto sin stock"));
    }







    [Fact]
    public async Task ConfirmAdd_UnitMode_CartRefusesOutOfStock_ShowsStockNoticeOnce_AndKeepsModalOpen()
    {
        var product = UnitProduct();
        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));
        var modal = await OpenUnitModalAsync(cut, product);
        _cartState
            .Setup(x => x.AddItem(product, null, It.IsAny<int>()))
            .ReturnsAsync(CartAddOutcome.OutOfStock);

        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnConfirm.InvokeAsync(2));

        cut.WaitForAssertion(() => Assert.Contains("Producto sin stock", cut.Markup));
        Assert.Single(cut.FindAll("div[role=alert]"), n => n.TextContent.Contains("Producto sin stock"));
        Assert.True(cut.FindComponent<PosAddItemModal>().Instance.Show);
    }

    [Fact]
    public async Task ConfirmAdd_WeightMode_CartRefusesOutOfStock_ShowsStockNoticeOnce_AndKeepsModalOpen()
    {
        var product = WeightProduct();
        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));
        var modal = await OpenWeightModalAsync(cut, product);
        _cartState
            .Setup(x => x.AddItem(product, It.IsAny<decimal?>(), It.IsAny<int>()))
            .ReturnsAsync(CartAddOutcome.OutOfStock);

        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnConfirm.InvokeAsync(1.5m));

        cut.WaitForAssertion(() => Assert.Contains("Producto sin stock", cut.Markup));
        Assert.Single(cut.FindAll("div[role=alert]"), n => n.TextContent.Contains("Producto sin stock"));
        Assert.True(cut.FindComponent<PosAddItemModal>().Instance.Show);
    }





    [Fact]
    public async Task OutOfStockRow_ConvergesLineSnapshot_WithoutSecondNotice()
    {
        var product = UnitProduct() with { Stock = 0 };
        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        var search = cut.FindComponent<ProductSearch>();
        await Renderer.Dispatcher.InvokeAsync(() => search.Instance.OnOutOfStock.InvokeAsync(product));

        _cartState.Verify(x => x.RefreshStockSnapshot(product), Times.Once);

        Assert.Empty(cut.FindAll("div[role=alert]"));
    }





    [Fact]
    public void Scan_OutOfStockUnitProduct_ShowsStockNotice_AndDoesNotAdd()
    {
        var product = UnitProduct() with { Stock = 0 };
        var productService = new Mock<IProductService>();
        productService
            .Setup(p => p.GetProductByBarcodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<ProductDto>(product, false, false, null, false));
        Services.AddSingleton(productService.Object);
        _cartState.Setup(x => x.HasAvailableStock(product)).Returns(false);

        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "5001234567891");

        cut.WaitForAssertion(() => Assert.Contains("Producto sin stock", cut.Markup));
        _cartState.Verify(x => x.AddItem(It.IsAny<ProductDto>(), It.IsAny<decimal?>(), It.IsAny<int>()), Times.Never);



        _cartState.Verify(x => x.RefreshStockSnapshot(product), Times.Once);
    }



    [Fact]
    public void Scan_OutOfStockWeightProduct_ShowsStockNotice_AndDoesNotOpenWeightModal()
    {
        var product = WeightProduct() with { Stock = 0 };
        var productService = new Mock<IProductService>();
        productService
            .Setup(p => p.GetProductByBarcodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<ProductDto>(product, false, false, null, false));
        Services.AddSingleton(productService.Object);
        _cartState.Setup(x => x.HasAvailableStock(product)).Returns(false);

        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "5001234567891");

        cut.WaitForAssertion(() => Assert.Contains("Producto sin stock", cut.Markup));
        Assert.False(cut.FindComponent<PosAddItemModal>().Instance.Show);

        _cartState.Verify(x => x.RefreshStockSnapshot(product), Times.Once);
    }


    [Fact]
    public void Scan_InStockUnitProduct_AddsToCart()
    {
        var product = UnitProduct();
        var productService = new Mock<IProductService>();
        productService
            .Setup(p => p.GetProductByBarcodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<ProductDto>(product, false, false, null, false));
        Services.AddSingleton(productService.Object);

        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "6001234567895");

        cut.WaitForAssertion(() => _cartState.Verify(
            x => x.AddItem(product, null, 1),
            Times.Once));
        Assert.DoesNotContain("Producto sin stock", cut.Markup);
    }





    [Fact]
    public void OverlappingScan_ShowsNeutralNotice_AndIsNotQueued()
    {
        var product = UnitProduct();
        var lookup = new TaskCompletionSource<QueryResult<ProductDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var productService = new Mock<IProductService>();
        productService
            .Setup(p => p.GetProductByBarcodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(lookup.Task);
        Services.AddSingleton(productService.Object);

        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "771001");
        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "771002");

        cut.WaitForAssertion(() => Assert.Contains("Escaneo omitido: se está procesando el escaneo anterior", cut.Markup));
        productService.Verify(
            p => p.GetProductByBarcodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);


        lookup.SetResult(new QueryResult<ProductDto>(product, false, false, null, false));
        cut.WaitForAssertion(() => _cartState.Verify(
            x => x.AddItem(product, null, 1),
            Times.Once));
    }








    [Fact]
    public void ShiftLoadQueryResultFailure_ShowsErrorStateWithRetry_NotOpenShiftGate()
    {
        _checkoutFacade
            .SetupSequence(f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Failure<CashShiftResponse>("boom", statusCode: 500))
            .ReturnsAsync(QueryResultFixtures.Success(new CashShiftResponse { OpenedAt = ShiftOpenedAtUtc, Status = "Open" }));

        var cut = Render<Checkout>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='shift-load-failed']")));
        Assert.Contains("Reintentar", cut.Markup);
        Assert.DoesNotContain("Abrí tu turno", cut.Markup);
        Assert.Empty(cut.FindComponents<ProductSearch>());

        cut.Find("[data-testid='shift-retry']").Click();

        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='shift-load-failed']"));

        _checkoutFacade.Verify(
            f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public void ShiftLoadThrows_ShowsErrorStateWithRetry_NotOpenShiftGate()
    {
        _checkoutFacade
            .Setup(f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));

        var cut = Render<Checkout>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='shift-load-failed']")));
        Assert.Contains("Reintentar", cut.Markup);
        Assert.DoesNotContain("Abrí tu turno", cut.Markup);
        Assert.Empty(cut.FindComponents<ProductSearch>());
    }



    [Fact]
    public void ShiftLoadNoContent_NullSuccess_ShowsClosedShiftGate_NotErrorState()
    {
        _checkoutFacade
            .Setup(f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(null, false, false, null, false));

        var cut = Render<Checkout>();

        cut.WaitForAssertion(() => Assert.Contains("Abrí tu turno", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='shift-load-failed']"));
    }

    [Fact]
    public void ShiftLoadNotFound404_ShowsClosedShiftGate_NotErrorState()
    {



        _checkoutFacade
            .Setup(f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Failure<CashShiftResponse>("No open shift found", statusCode: 404));

        var cut = Render<Checkout>();

        cut.WaitForAssertion(() => Assert.Contains("Abrí tu turno", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='shift-load-failed']"));
    }
}
