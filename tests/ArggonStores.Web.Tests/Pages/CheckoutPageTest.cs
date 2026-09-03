using System.Globalization;
using System.Reflection;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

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
    private readonly Guid _storeId = Guid.NewGuid();

    public CheckoutPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);

        _cartState.SetupGet(x => x.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(x => x.GetSubTotal()).Returns(0m);
        _cartState.Setup(x => x.GetTaxTotal()).Returns(0m);
        _cartState.Setup(x => x.GetTotal()).Returns(0m);
        Services.AddSingleton(_cartState.Object);

        var checkoutFacade = new Mock<ICheckoutFacade>();
        checkoutFacade
            .Setup(f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(
                new CashShiftResponse { OpenedAt = ShiftOpenedAtUtc, Status = "Open" },
                false, false, null, false));
        Services.AddSingleton(checkoutFacade.Object);
        Services.AddSingleton(new Mock<ISaleService>().Object);
        Services.AddSingleton(new Mock<IPaymentPreferenceService>().Object);
        Services.AddSingleton(new Mock<IProductService>().Object);
        Services.AddSingleton(new Mock<ICategoryService>().Object);
        Services.AddSingleton(new Mock<IBarcodeScanService>().Object);
        Services.AddSingleton(new Mock<IApiClient>().Object);
        // Shift modals self-inject ICashShiftService directly (repo pattern).
        Services.AddSingleton(new Mock<ICashShiftService>().Object);
        Services.AddSingleton(new Mock<IReceiptPrintService>().Object);
        Services.AddSingleton(new Mock<IStoreCrudService>().Object);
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

        cut.WaitForAssertion(() => Assert.Contains("Turno Abierto", cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Exactly(2));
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

        cut.WaitForAssertion(() => Assert.Contains("Turno Abierto", cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.Format(
                It.Is<DateTimeOffset>(dto => dto.Offset == TimeSpan.Zero && dto.Hour == 3),
                DateTimeFormats.TimeOnly,
                BuenosAires),
            Times.Once);
    }

    [Fact]
    public void Page_Injects_Exactly_Five_Services()
    {
        // openspec checkout-facade-and-card-payment-extraction: after the card
        // and shift-status extractions the page must keep exactly these 5
        // injections and no more (IJSRuntime and IPaymentPreferenceService
        // moved into CheckoutCardPayment; IDateTimeZoneService into
        // CheckoutShiftStatus).
        var injections = typeof(Checkout)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(p => p.GetCustomAttributes(typeof(InjectAttribute), true).Any())
            .Select(p => p.PropertyType.Name)
            .OrderBy(n => n)
            .ToList();

        Assert.Equal(5, injections.Count);
        Assert.Equal(
            new[] { nameof(IBarcodeScanService), nameof(ICartState), nameof(ICheckoutFacade), nameof(IAuthState), nameof(IProductService) }.OrderBy(n => n),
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

    private async Task<IRenderedComponent<UnitProductModal>> OpenUnitModalAsync(IRenderedComponent<Checkout> cut, ProductDto product)
    {
        var search = cut.FindComponent<ProductSearch>();
        await Renderer.Dispatcher.InvokeAsync(() => search.Instance.OnProductSelect.InvokeAsync(product));
        return cut.FindComponent<UnitProductModal>();
    }

    [Fact]
    public async Task ConfirmUnit_AwaitsAddItem_AddsLineAndClosesModal()
    {
        var product = UnitProduct();
        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno Abierto", cut.Markup));

        var modal = await OpenUnitModalAsync(cut, product);
        Assert.True(modal.Instance.Show);

        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnConfirm.InvokeAsync(2));

        _cartState.Verify(x => x.AddItem(product, null, 2), Times.Once);
        Assert.False(cut.FindComponent<UnitProductModal>().Instance.Show);
    }

    [Fact]
    public async Task ConfirmUnit_AddItemFault_SurfacesThroughComponentErrorPath()
    {
        var failure = new InvalidOperationException("cart add failed");
        _cartState
            .Setup(x => x.AddItem(It.IsAny<ProductDto>(), It.IsAny<decimal?>(), It.IsAny<int>()))
            .ThrowsAsync(failure);
        var product = UnitProduct();
        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno Abierto", cut.Markup));

        var modal = await OpenUnitModalAsync(cut, product);

        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnConfirm.InvokeAsync(2));

        _cartState.Verify(x => x.AddItem(product, null, 2), Times.Once);
        var dispatched = await Task.WhenAny(
            Renderer.UnhandledException,
            Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(Renderer.UnhandledException, dispatched);
        var dispatchedException = await Renderer.UnhandledException;
        Assert.Same(failure, dispatchedException);
        // Failure path keeps the modal open so the error boundary/crash takes over
        // the UI with the user's selection context preserved.
        Assert.True(cut.FindComponent<UnitProductModal>().Instance.Show);
    }

    // Documented deviation: a failed cash sale must NOT clear the cart — the
    // facade preserves it so the cashier can retry without re-scanning items.
    [Fact]
    public async Task CompleteSale_Failure_RetainsCart()
    {
        var facade = new Mock<ICheckoutFacade>();
        facade
            .Setup(f => f.CompleteCashSaleAsync(It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutSaleResult { Success = false, ErrorMessage = "boom" });
        facade
            .Setup(f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(
                new CashShiftResponse { OpenedAt = ShiftOpenedAtUtc, Status = "Open" },
                false, false, null, false));
        Services.AddSingleton(facade.Object);

        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Contains("Turno Abierto", cut.Markup));

        var modal = cut.FindComponent<CheckoutPaymentModal>();
        await Renderer.Dispatcher.InvokeAsync(() => modal.Instance.OnComplete.InvokeAsync((0m, "efectivo")));

        facade.Verify(f => f.CompleteCashSaleAsync(0m, "efectivo", It.IsAny<CancellationToken>()), Times.Once);
        _cartState.Verify(x => x.ClearCart(), Times.Never);
        cut.WaitForAssertion(() => Assert.Contains("Error en venta: boom", cut.Markup));
        Assert.DoesNotContain("Venta #", cut.Markup);
    }
}
