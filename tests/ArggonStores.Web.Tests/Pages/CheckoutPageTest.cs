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

        // Existing tests exercise the authenticated boot: the shift probe runs
        // (bug-unauthenticated-boot-probes-emit-401s-in-the-console makes the
        // unauthenticated boot an explicit opt-in case below).
        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.IsAuthenticated).Returns(true);
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);

        _cartState.SetupGet(x => x.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(x => x.GetSubTotal()).Returns(0m);
        _cartState.Setup(x => x.GetTaxTotal()).Returns(0m);
        _cartState.Setup(x => x.AreTaxesEnabled).Returns(true); _cartState.Setup(x => x.GetTaxTotal()).Returns(0m);
        _cartState.Setup(x => x.GetTotal()).Returns(0m);
        // Direct-add paths (scanner) consult the cart-level available-stock gate;
        // in stock by default so the out-of-stock cases opt in explicitly.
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
        // #973 S2: PosLayout reads IStoreAccessState; an unrestricted store keeps these tests about checkout.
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
        access.SetupGet(x => x.BillingCtaHref).Returns("/inventory/store-settings");
        access.SetupGet(x => x.BillingCtaLabel).Returns("Ir a Configuración");
        access.Setup(x => x.EnsureLoadedAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Services.AddSingleton(access.Object);
        Services.AddSingleton(new Mock<IApiClient>().Object);
        // Shift modals self-inject ICashShiftService directly (repo pattern).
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

        // The authenticated fixture above mounts PosLayout's PendingOrdersSidebar in
        // RenderPosLayoutWithCheckout; these are its remaining collaborators (the
        // sidebar's own behavior is covered by PendingOrdersSidebarTest).
        Services.AddSingleton(new Mock<IOrderService>().Object);
        Services.AddSingleton(new Mock<ISaleService>().Object);
        Services.AddSingleton(new Mock<IOrdersHubClient>().Object); // OrdersHubStatusChip
        var pendingOrdersPoller = new Mock<IPendingOrdersPoller>();
        pendingOrdersPoller.Setup(p => p.RefreshAsync()).ReturnsAsync(true);
        pendingOrdersPoller.Setup(p => p.GetPending()).Returns(new List<EcommerceOrderDto>());
        Services.AddSingleton(pendingOrdersPoller.Object);

        // The page subscribes to the quick-add service's out-of-stock refusal to
        // render the existing no-stock notice (bug-pos-quick-add-bypasses-stock-gate).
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

    // bug-unauthenticated-boot-probes-emit-401s-in-the-console: a cold unauthenticated
    // boot at "/" used to fire this page's authed current-shift probe before PosLayout's
    // guard redirected to /login — a guaranteed 401 (plus the layout's own ShiftBadgePopover
    // probe) logged to the console and masking real errors. With no session the probe is
    // skipped: the closed-shift gate renders immediately and the POS UI never mounts, so
    // ProductSearch's own authed categories fetch (mounted by the old transient loading
    // state) never fires either.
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

    // The authenticated boot is unaffected: the shift probe still runs exactly once,
    // the shift status renders from its response.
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
        // openspec checkout-facade-and-card-payment-extraction: after the card
        // and shift-status extractions the page must keep exactly these 6
        // injections and no more (IJSRuntime and IPaymentPreferenceService
        // moved into CheckoutCardPayment; IDateTimeZoneService into
        // CheckoutShiftStatus). ILogger was added with the 241 error-surface
        // change so catch blocks log exception detail instead of showing it.
        // IPosQuickAddService joined them with the quick-add stock gate
        // (bug-pos-quick-add-bypasses-stock-gate): the page renders the refusal the
        // layout-bound hotkeys raise.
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

    // The checkout page opens the unit/weight modals through ProductSearch's
    // OnProductSelect, which is behind a 300 ms real-timer debounce. Driving the
    // search UI in bUnit would be flaky, so the modal flow is exercised by
    // invoking the same EventCallbacks the components invoke, verifying the
    // Checkout page wiring end to end (modal → handler → CartState.AddItem).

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

    // Render<Checkout>() alone does NOT apply the default layout in bUnit, so the
    // LoggingErrorBoundary that PosLayout wraps @Body with would be absent from the
    // tree and a dispatched fault would land in Renderer.UnhandledException instead.
    // To assert the real user-visible surface, render PosLayout itself with Checkout
    // as its Body: the fault is then contained by the boundary, exactly as in the app.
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
        // NOTE: only `layout.Markup` is valid across a fault — the Checkout subtree is
        // discarded once the boundary trips, disposing its IRenderedComponent.
        layout.WaitForAssertion(() => Assert.Contains("Turno abierto", layout.Markup));
        return layout;
    }

    // ErrorBoundaryBase.CurrentException is protected; read it via reflection so the
    // tests can assert which fault the boundary caught without widening the API.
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

        // Hold the modal component instance: once the boundary trips, the page subtree
        // (including the modal) is discarded and bUnit's rendered wrapper is disposed.
        var modalInstance = modal.Instance;

        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnConfirm.InvokeAsync(1.5m));

        _cartState.Verify(x => x.AddItem(product, 1.5m, 1), Times.Once);

        // The PosLayout error boundary contains the fault and shows the error view
        // in place of the page content — no Renderer.UnhandledException escape.
        var boundary = layout.FindComponent<LoggingErrorBoundary>();
        Assert.Same(failure, BoundaryException(boundary));
        layout.WaitForAssertion(() => Assert.Contains("Ocurrió un error inesperado", layout.Markup));

        // Failure path keeps the modal open (the handler returns before closing it),
        // so the user's weight selection context is preserved behind the error view.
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

        // Hold the modal component instance: once the boundary trips, the page subtree
        // (including the modal) is discarded and bUnit's rendered wrapper is disposed.
        var modalInstance = modal.Instance;

        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnConfirm.InvokeAsync(2));

        _cartState.Verify(x => x.AddItem(product, null, 2), Times.Once);

        // The PosLayout error boundary contains the dispatched fault and shows the
        // error view in place of the page content — no Renderer.UnhandledException escape.
        var boundary = layout.FindComponent<LoggingErrorBoundary>();
        Assert.Same(failure, BoundaryException(boundary));
        layout.WaitForAssertion(() => Assert.Contains("Ocurrió un error inesperado", layout.Markup));

        // Failure path keeps the modal open so the error boundary takes over
        // the UI with the user's selection context preserved.
        Assert.True(modalInstance.Show);
    }

    // Documented deviation: a failed cash sale must NOT clear the cart — the
    // facade preserves it so the cashier can retry without re-scanning items.
    // bug-pos-scan-out-of-stock-silent-add: the rejection now keeps the payment
    // modal open and shows the server's reason (which names the offending
    // product/line) inside the modal, instead of closing behind a generic toast.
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

        // Open the payment modal on the cash step, as the real flow does.
        cut.Find("#pos-pay-now").Click();
        cut.WaitForAssertion(() => Assert.True(cut.FindComponent<CheckoutPaymentModal>().Instance.Show));
        cut.FindComponent<CheckoutPaymentModal>().FindAll("button")
            .First(b => b.TextContent.Contains("Efectivo")).Click();

        var modal = cut.FindComponent<CheckoutPaymentModal>();
        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnComplete.InvokeAsync((10m, "Cash")));

        facade.Verify(f => f.CompleteCashSaleAsync(10m, "Cash", It.IsAny<CancellationToken>()), Times.Once);
        _cartState.Verify(x => x.ClearCart(), Times.Never);
        cut.WaitForAssertion(() => Assert.Contains("Insufficient stock for product Apple Juice 1L.", cut.Markup));
        // The modal stays open with the reason visible so the cashier can cancel
        // and fix the offending cart line.
        Assert.True(cut.FindComponent<CheckoutPaymentModal>().Instance.Show);
        Assert.DoesNotContain("Venta #", cut.Markup);
    }

    // bug-pos-quick-add-bypasses-stock-gate: the Ctrl+Shift+digit hotkeys are bound
    // in the POS layout, which owns no toast surface, so the page renders the refusal
    // the quick-add service raises. Same single notice as search and scan — no modal,
    // no second message.
    [Fact]
    public void QuickAdd_OutOfStockRefusal_ShowsStockNotice_ExactlyOnce()
    {
        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        _quickAddService.Raise(s => s.OutOfStockRefused += null);

        cut.WaitForAssertion(() => Assert.Contains("Producto sin stock", cut.Markup));
        Assert.Single(cut.FindAll("div[role=alert]"), n => n.TextContent.Contains("Producto sin stock"));
    }

    // PosAddItemModal caps its draft at the available stock (canAdd), so a refusal
    // from ConfirmAdd means the reservation changed between the modal's last render
    // and the commit. Both of the modal's modes go through the single ConfirmAdd
    // handler since #517, so both are covered: the refusal must surface the one
    // existing notice exactly once and keep the modal open rather than throwing
    // into the page's error boundary.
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

    // The search row's zero-stock refusal never reaches AddItem (ProductSearch gates
    // and shows its own toast), so the page receives it through OnOutOfStock and
    // converges the cart line's recorded snapshot with the row's fresh data
    // (task-snapshot-refresh-upfront-paths) — no second notice is raised here.
    [Fact]
    public async Task OutOfStockRow_ConvergesLineSnapshot_WithoutSecondNotice()
    {
        var product = UnitProduct() with { Stock = 0 };
        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno abierto", cut.Markup));

        var search = cut.FindComponent<ProductSearch>();
        await Renderer.Dispatcher.InvokeAsync(() => search.Instance.OnOutOfStock.InvokeAsync(product));

        _cartState.Verify(x => x.RefreshStockSnapshot(product), Times.Once);
        // The search surface owns the refusal message; the page adds none of its own.
        Assert.Empty(cut.FindAll("div[role=alert]"));
    }

    // bug-pos-scan-out-of-stock-silent-add: the scanner used to add an
    // out-of-stock product silently and the cashier only learned at checkout
    // (API 400). The scan path now applies the same available-stock gate as the
    // search path and shows the same visible notice.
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
        // The up-front refusal carries the lookup's fresh stock: the page converges
        // the existing line's recorded snapshot before the notice
        // (task-snapshot-refresh-upfront-paths).
        _cartState.Verify(x => x.RefreshStockSnapshot(product), Times.Once);
    }

    // A scanned out-of-stock weight product must be refused before the
    // weight-entry modal opens, exactly like the search path blocks the row.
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
        // Same snapshot convergence as the unit-product scan refusal.
        _cartState.Verify(x => x.RefreshStockSnapshot(product), Times.Once);
    }

    // The in-stock scan path still consults the gate and adds normally.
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

    // task-pos-surface-silent-failures-to-cashier: a scan arriving while a
    // previous scan's lookup is still in progress used to be discarded with no
    // feedback. It is still not queued (one accepted scan = one cart mutation),
    // but the cashier must see a neutral notice, and only one lookup runs.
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

        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "771001"); // starts processing
        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "771002"); // overlaps → discarded

        cut.WaitForAssertion(() => Assert.Contains("Escaneo omitido: se está procesando el escaneo anterior", cut.Markup));
        productService.Verify(
            p => p.GetProductByBarcodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);

        // The first scan still completes its single cart mutation afterwards.
        lookup.SetResult(new QueryResult<ProductDto>(product, false, false, null, false));
        cut.WaitForAssertion(() => _cartState.Verify(
            x => x.AddItem(product, null, 1),
            Times.Once));
    }

    // ---- Shift load failure states (bug-misleading-failure-states) ----------
    // A failed current-shift load must never masquerade as the closed-shift
    // gate ("Abrí tu turno para empezar") — the server shift may be open. A
    // non-404 QueryResult failure or a thrown fetch renders the honest
    // recoverable error with "Reintentar" re-running LoadCurrentShift; the
    // API's 404 "No open shift found" keeps the gate legitimate.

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
        // Exactly the initial probe + one explicit retry.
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

    // issue #693: the API now answers 204 for no open shift, which the query
    // cache surfaces as a successful null result — still the closed-shift gate.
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
        // The API's documented "No open shift found" (CashController: NotFound on
        // a null current shift) is a genuinely closed shift — the open-shift gate
        // is the correct surface, not the failure state.
        _checkoutFacade
            .Setup(f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Failure<CashShiftResponse>("No open shift found", statusCode: 404));

        var cut = Render<Checkout>();

        cut.WaitForAssertion(() => Assert.Contains("Abrí tu turno", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='shift-load-failed']"));
    }
}
