using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop.Infrastructure;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// StorefrontCartAside live-region announcements under the REAL cart-state
/// notification sequence (bug-cart-stock-rejection-not-announced). The state raises
/// <c>OnChange</c> several times per user action — the optimistic mutation,
/// <c>SetSyncing(true)</c>, the failing sync's <c>SetSyncing(false)</c> and the
/// post-response settle — and only the transition that first carries the rejection
/// has an alert to announce. The announcement must SURVIVE the later notifications
/// that announce nothing, the polite channel must not state the opposite of the
/// rejection, and a resolved error must blank the assertive span so the SAME
/// rejection announced again is still a live-region change.
///
/// These tests drive the real <see cref="StorefrontCartState"/> over a mocked
/// <see cref="IStorefrontService"/> (no hand-rolled notification script), the real
/// aside and real stepper/recovery clicks, so the whole production notification
/// burst runs; localStorage is a no-op JS mock and the clock is a
/// <see cref="FakeTimeProvider"/> (determinism, spec-test-suite-determinism-129).
/// </summary>
public class StorefrontCartAsideLiveRegionTest : BunitContext
{
    private const string RejectionMessageFragment = "No hay suficiente stock";
    private static readonly Guid ServerCartId = Guid.NewGuid();

    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly StorefrontCartState _cart;
    private readonly StorefrontProductDto _product = MakeStorefrontProduct(name: "Manzanas", stock: 3m, unitType: CartItem.UnitTypeUnit);

    /// <summary>Server answers the upsert with a coded insufficient-stock rejection.</summary>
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

        // Emptying the cart deletes it server-side; a failed delete has no line to
        // blame, so the rejection lands on the cart-level banner.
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

        // Factory registration so the context owns the state container's lifetime:
        // it holds a persistence timer and a mutation gate, and bUnit disposes what
        // its own service provider created.
        Services.AddSingleton<IStorefrontCartState>(_ => _cart);
        Services.AddSingleton(Mock.Of<ICustomerSessionState>());
    }

    // Structured insufficient-stock rejection, as the API emits it (code + availableQuantity).
    private static ApiException InsufficientStockRejection() =>
        new((int)System.Net.HttpStatusCode.BadRequest,
            """{"title":"Bad Request","status":400,"code":"insufficient-stock","availableQuantity":2}""",
            "Bad Request");

    private async Task<IRenderedComponent<StorefrontCartAside>> RenderAsideWithOneSyncedLine()
    {
        // Synced BEFORE the first render, so the aside seeds its announcement
        // baselines on a clean cart and the rejection below is a real transition.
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

    // The QA repro: a rejected quantity edit must be announced assertively, and the
    // polite channel must not claim the quantity was updated — the server refused it.
    [Fact]
    public async Task RejectedQuantityUpdate_IsAnnouncedAssertively_AndPoliteChannelDoesNotContradict()
    {
        var cut = await RenderAsideWithOneSyncedLine();
        _rejectUpserts = true;

        ClickIncrement(cut, _product.Id);

        cut.WaitForAssertion(() => Assert.Contains(RejectionMessageFragment, AlertText(cut)));
        // The rejection is the salient event; announcing "Cantidad actualizada."
        // politely would state the opposite of what the server just returned.
        Assert.DoesNotContain("Cantidad actualizada", StatusText(cut));
    }

    // The alert must survive the notifications that carry nothing new (the sync
    // flag flipping back and the post-response settle both fire after the
    // rejection was announced) — before the fix the span was blanked again within
    // the same render batch and the rejection never reached assistive technology.
    [Fact]
    public async Task RejectedQuantityUpdate_AlertSurvivesTheSettleNotifications()
    {
        var cut = await RenderAsideWithOneSyncedLine();
        _rejectUpserts = true;

        ClickIncrement(cut, _product.Id);

        cut.WaitForAssertion(() => Assert.Contains(RejectionMessageFragment, AlertText(cut)));

        // Later notifications with the error still on screen: the visible error
        // banner stays, and so must the announcement of it.
        var before = cut.RenderCount;
        await _cart.SyncCartWithServer();
        cut.WaitForAssertion(() => Assert.True(cut.RenderCount > before));
        Assert.Contains(RejectionMessageFragment, AlertText(cut));
    }

    // A resolved error blanks the assertive span, so a repeat of the SAME message
    // is a live-region change again and gets announced a second time.
    [Fact]
    public async Task RejectionAnnouncedAgain_AfterTheErrorWasResolved_IsStillAnnounced()
    {
        var cut = await RenderAsideWithOneSyncedLine();
        _rejectUpserts = true;

        ClickIncrement(cut, _product.Id);
        cut.WaitForAssertion(() => Assert.Contains(RejectionMessageFragment, AlertText(cut)));

        // Resolve it: the adjust recovery action clears the line error server-side.
        _rejectUpserts = false;
        cut.Find($"button[data-testid='cart-error-adjust-{_product.Id}']").Click();
        cut.WaitForAssertion(() => Assert.Equal(string.Empty, AlertText(cut)));

        // Same rejection, same text: it must be announced again.
        _rejectUpserts = true;
        ClickIncrement(cut, _product.Id);
        cut.WaitForAssertion(() => Assert.Contains(RejectionMessageFragment, AlertText(cut)));
    }

    // Cart-level rejections (a swallowed failure with no applicable line) surface on
    // the visible banner, which carries role="alert" itself — so they are announced
    // assertively without feeding the sr-only alert span a second copy of the same
    // text. The line-error alert span stays empty for them.
    [Fact]
    public async Task CartLevelRejection_IsAnnouncedByItsOwnAlertBanner_NotByTheLiveRegion()
    {
        var cut = await RenderAsideWithOneSyncedLine();
        _rejectUpserts = true;

        // A removal has no line to blame: the rejection lands on the cart banner.
        cut.Find($"button[data-testid='cart-remove-{_product.Id}']").Click();

        cut.WaitForAssertion(() =>
        {
            var banner = cut.Find("[data-testid='cart-level-error']");
            Assert.Equal("alert", banner.GetAttribute("role"));
        });
        Assert.Equal(string.Empty, AlertText(cut));
    }
}
