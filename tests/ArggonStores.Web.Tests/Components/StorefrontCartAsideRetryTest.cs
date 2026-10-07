using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// StorefrontCartAside cart-level retry button (OpenSpec
/// disable-cart-retry-sync-button, tasks 2.1–2.3): the <c>cart-retry-sync</c>
/// action is disabled while a sync is in flight, the handler guard drops
/// activations that bypass the disabled attribute, and a leading-edge
/// cooldown (~1.5s) absorbs double-clicks right after an attempt.
///
/// Cooldown determinism (task-issue-29): the cooldown reads the component's
/// <see cref="TimeProvider"/> parameter, so tests pass a
/// <see cref="FakeTimeProvider"/> and advance the clock across the 1.5s
/// window — the gating logic is exercised through real clicks with no real
/// waits, no reflection on private state.
/// </summary>
public class StorefrontCartAsideRetryTest : BunitContext
{
    private static readonly TimeSpan RetrySyncCooldown = TimeSpan.FromSeconds(1.5);

    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly Mock<ICustomerSessionState> _customerSession = new();
    private readonly FakeTimeProvider _time = new();

    public StorefrontCartAsideRetryTest()
    {
        _cartState.Setup(c => c.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTotal()).Returns(0m);
        _cartState.Setup(c => c.SyncCartWithServer()).Returns(Task.CompletedTask);
        _cartState.Setup(c => c.AreTaxesEnabled).Returns(true); _cartState.Setup(c => c.SyncCartWithServer()).Returns(Task.CompletedTask);

        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_customerSession.Object);
    }

    private IRenderedComponent<StorefrontCartAside> RenderAside()
    {
        var cut = Render<StorefrontCartAside>(p =>
        {
            p.Add(c => c.CurrencySymbol, "$");
            p.Add(c => c.TimeProvider, _time);
        });
        return cut;
    }

    private void SetCartError(CartLineError? error) =>
        _cartState.Setup(c => c.CartError).Returns(error);

    private void SetIsSyncing(bool isSyncing) =>
        _cartState.SetupGet(c => c.IsSyncing).Returns(isSyncing);

    // Task 2.1: the button renders disabled while IsSyncing is true.
    [Fact]
    public void RetryButton_DisabledWhileSyncing()
    {
        SetCartError(new CartLineError("sync_failed", "Error de sincronización", null));
        SetIsSyncing(true);

        var cut = RenderAside();

        var button = cut.Find("[data-testid='cart-retry-sync']");
        Assert.NotNull(button.GetAttribute("disabled"));
    }

    // Task 2.1: the button is enabled again once the sync finishes.
    [Fact]
    public void RetryButton_EnabledWhenNotSyncing()
    {
        SetCartError(new CartLineError("sync_failed", "Error de sincronización", null));
        SetIsSyncing(false);

        var cut = RenderAside();

        var button = cut.Find("[data-testid='cart-retry-sync']");
        Assert.Null(button.GetAttribute("disabled"));
    }

    // Task 2.2: handler guard — clicking while IsSyncing is true (e.g. markup
    // manipulated via devtools) must not enqueue a sync.
    [Fact]
    public async Task RetryClick_WhileSyncing_DoesNotCallSyncCartWithServer()
    {
        SetCartError(new CartLineError("sync_failed", "Error de sincronización", null));
        SetIsSyncing(true);

        var cut = RenderAside();

        cut.Find("[data-testid='cart-retry-sync']").Click();
        await Task.Delay(1); // let the handler's returned task settle

        _cartState.Verify(c => c.SyncCartWithServer(), Times.Never);
    }

    // Task 2.3 (cooldown, immediate re-click): the first click dispatches and
    // stamps the cooldown; a second click inside the 1.5s window is dropped.
    // Both clicks run against the same FakeTimeProvider instant, so the drop
    // is fully deterministic — no sleeps, no reflection (task-issue-29).
    [Fact]
    public void RetryClick_SecondClickWithinCooldown_IsIgnored()
    {
        SetCartError(new CartLineError("sync_failed", "Error de sincronización", null));
        SetIsSyncing(false);

        var cut = RenderAside();
        cut.Find("[data-testid='cart-retry-sync']").Click();
        cut.Find("[data-testid='cart-retry-sync']").Click();

        _cartState.Verify(c => c.SyncCartWithServer(), Times.Once);
    }

    // Task 2.3 (cooldown, post-window): after the fake clock advances beyond
    // the 1.5s window, the next click dispatches a new sync.
    [Fact]
    public void RetryClick_AfterCooldown_CallsSyncCartWithServer()
    {
        SetCartError(new CartLineError("sync_failed", "Error de sincronización", null));
        SetIsSyncing(false);

        var cut = RenderAside();
        cut.Find("[data-testid='cart-retry-sync']").Click();
        _time.Advance(RetrySyncCooldown + TimeSpan.FromMilliseconds(500));
        cut.Find("[data-testid='cart-retry-sync']").Click();

        _cartState.Verify(c => c.SyncCartWithServer(), Times.Exactly(2));
    }

    // Cooldown boundary: the window is a strict "elapsed < cooldown" check, so
    // a click exactly 1.5s after the last attempt passes. Deterministic only
    // because the clock is a FakeTimeProvider (task-issue-29).
    [Fact]
    public void RetryClick_ExactlyAtCooldownBoundary_IsAccepted()
    {
        SetCartError(new CartLineError("sync_failed", "Error de sincronización", null));
        SetIsSyncing(false);

        var cut = RenderAside();
        cut.Find("[data-testid='cart-retry-sync']").Click();
        _time.Advance(RetrySyncCooldown);
        cut.Find("[data-testid='cart-retry-sync']").Click();

        _cartState.Verify(c => c.SyncCartWithServer(), Times.Exactly(2));
    }

    // Baseline for the default timestamp: the first ever click (field still
    // default DateTimeOffset.MinValue) passes the cooldown and dispatches the sync.
    [Fact]
    public void RetryClick_FirstClick_PassesCooldownAndCallsSync()
    {
        SetCartError(new CartLineError("sync_failed", "Error de sincronización", null));
        SetIsSyncing(false);

        var cut = RenderAside();

        cut.Find("[data-testid='cart-retry-sync']").Click();

        _cartState.Verify(c => c.SyncCartWithServer(), Times.Once);
    }
}
