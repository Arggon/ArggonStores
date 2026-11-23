using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop.Infrastructure;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;


















public class StorefrontCartAsideLiveRegionTest : BunitContext
{
    private const string RejectionMessageFragment = "No hay suficiente stock";
    private static readonly Guid ServerCartId = Guid.NewGuid();

    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly StorefrontCartState _cart;
    private readonly StorefrontProductDto _product = MakeStorefrontProduct(name: "Manzanas", stock: 3m, unitType: CartItem.UnitTypeUnit);


    private bool _rejectUpserts;

    public StorefrontCartAsideLiveRegionTest()
    {
        var module = new Mock<IJSObjectReference>();
        module.Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]>())).ReturnsAsync((string?)null);
        module.Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]>())).Returns(new ValueTask<IJSVoidResult>());
        var jsRuntime = new Mock<IJSInProcessRuntime>();
        jsRuntime.Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]>())).ReturnsAsync(module.Object);

        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(() => _rejectUpserts
                ? Task.FromException<PublicCartDto>(InsufficientStockRejection())
                : Task.FromResult(new PublicCartDto { Id = ServerCartId }));



        _storefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(() => _rejectUpserts
                ? Task.FromException(InsufficientStockRejection())
                : Task.CompletedTask);

        _cart = new StorefrontCartState(
            new LocalStorage(jsRuntime.Object),
            _storefrontService.Object,
            Mock.Of<ILogger<StorefrontCartState>>(),
            new TestFeatureFlags(),
            new FakeTimeProvider());
        _cart.SetSubdomain("test-store");




        Services.AddSingleton<IStorefrontCartState>(_ => _cart);
        Services.AddSingleton(Mock.Of<ICustomerSessionState>());
    }


    private static ApiException InsufficientStockRejection() =>
        new((int)System.Net.HttpStatusCode.BadRequest,
            """{"title":"Bad Request","status":400,"code":"insufficient-stock","availableQuantity":2}""",
            "Bad Request");

    private async Task<IRenderedComponent<StorefrontCartAside>> RenderAsideWithOneSyncedLine()
    {


        await _cart.AddItem(_product);

        var cut = Render<StorefrontCartAside>(p => p.Add(c => c.CurrencySymbol, "$"));
        cut.WaitForAssertion(() => Assert.Contains($"cart-line-{_product.Id}", cut.Markup));
        return cut;
    }

    private static void ClickIncrement(IRenderedComponent<StorefrontCartAside> cut, Guid productId)
        => cut.Find($"div[data-testid='cart-line-{productId}'] button[aria-label='Aumentar cantidad']").Click();

    private static string AlertText(IRenderedComponent<StorefrontCartAside> cut)
        => cut.Find("[data-testid='cart-live-region'] span[role='alert']").TextContent.Trim();

    private static string StatusText(IRenderedComponent<StorefrontCartAside> cut)
        => cut.Find("[data-testid='cart-live-region'] span[role='status']").TextContent.Trim();



    [Fact]
    public async Task RejectedQuantityUpdate_IsAnnouncedAssertively_AndPoliteChannelDoesNotContradict()
    {
        var cut = await RenderAsideWithOneSyncedLine();
        _rejectUpserts = true;

        ClickIncrement(cut, _product.Id);

        cut.WaitForAssertion(() => Assert.Contains(RejectionMessageFragment, AlertText(cut)));


        Assert.DoesNotContain("Cantidad actualizada", StatusText(cut));
    }





    [Fact]
    public async Task RejectedQuantityUpdate_AlertSurvivesTheSettleNotifications()
    {
        var cut = await RenderAsideWithOneSyncedLine();
        _rejectUpserts = true;

        ClickIncrement(cut, _product.Id);

        cut.WaitForAssertion(() => Assert.Contains(RejectionMessageFragment, AlertText(cut)));



        var before = cut.RenderCount;
        await _cart.SyncCartWithServer();
        cut.WaitForAssertion(() => Assert.True(cut.RenderCount > before));
        Assert.Contains(RejectionMessageFragment, AlertText(cut));
    }



    [Fact]
    public async Task RejectionAnnouncedAgain_AfterTheErrorWasResolved_IsStillAnnounced()
    {
        var cut = await RenderAsideWithOneSyncedLine();
        _rejectUpserts = true;

        ClickIncrement(cut, _product.Id);
        cut.WaitForAssertion(() => Assert.Contains(RejectionMessageFragment, AlertText(cut)));


        _rejectUpserts = false;
        cut.Find($"button[data-testid='cart-error-adjust-{_product.Id}']").Click();
        cut.WaitForAssertion(() => Assert.Equal(string.Empty, AlertText(cut)));


        _rejectUpserts = true;
        ClickIncrement(cut, _product.Id);
        cut.WaitForAssertion(() => Assert.Contains(RejectionMessageFragment, AlertText(cut)));
    }





    [Fact]
    public async Task CartLevelRejection_IsAnnouncedByItsOwnAlertBanner_NotByTheLiveRegion()
    {
        var cut = await RenderAsideWithOneSyncedLine();
        _rejectUpserts = true;


        cut.Find($"button[data-testid='cart-remove-{_product.Id}']").Click();

        cut.WaitForAssertion(() =>
        {
            var banner = cut.Find("[data-testid='cart-level-error']");
            Assert.Equal("alert", banner.GetAttribute("role"));
        });
        Assert.Equal(string.Empty, AlertText(cut));
    }
}
