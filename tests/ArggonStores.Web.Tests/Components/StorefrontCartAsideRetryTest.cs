using System.Reflection;
using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// StorefrontCartAside cart-level retry button (OpenSpec
/// disable-cart-retry-sync-button, tasks 2.1–2.3): the <c>cart-retry-sync</c>
/// action is disabled while a sync is in flight, the handler guard drops
/// activations that bypass the disabled attribute, and a leading-edge
/// cooldown (~1.5s) absorbs double-clicks right after an attempt.
///
/// Cooldown determinism (design D3 / risk note): the component reads
/// <see cref="DateTime.UtcNow"/> directly (no TimeProvider in this codebase's
/// component patterns), so instead of sleeping the tests manipulate the
/// private <c>_lastRetrySyncAttemptUtc</c> timestamp via reflection:
/// setting it to "just now" deterministically blocks the immediate second
/// click, and setting it to "2s ago" deterministically exercises the
/// post-cooldown path — no real waits, no flakiness.
/// </summary>
public class StorefrontCartAsideRetryTest : BunitContext
{
    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly Mock<ICustomerSessionState> _customerSession = new();
    private readonly Mock<IToastService> _toastService = new();

    public StorefrontCartAsideRetryTest()
    {
        _cartState.Setup(c => c.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTotal()).Returns(0m);
        _cartState.Setup(c => c.SyncCartWithServer()).Returns(Task.CompletedTask);

        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_customerSession.Object);
        Services.AddSingleton(_toastService.Object);
    }

    private IRenderedComponent<StorefrontCartAside> RenderAside()
    {
        var cut = Render<StorefrontCartAside>(p => p.Add(c => c.CurrencySymbol, "$"));
        return cut;
    }

    private void SetCartError(CartLineError? error) =>
        _cartState.Setup(c => c.CartError).Returns(error);

    private void SetIsSyncing(bool isSyncing) =>
        _cartState.SetupGet(c => c.IsSyncing).Returns(isSyncing);

    /// <summary>Reflectively sets the component's private cooldown timestamp (design D3 determinism workaround).</summary>
    private static void SetLastRetryAttemptUtc(IRenderedComponent<StorefrontCartAside> cut, DateTime value)
    {
        var field = typeof(StorefrontCartAside).GetField("_lastRetrySyncAttemptUtc",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        field!.SetValue(cut.Instance, value);
    }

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

    // Task 2.3 (cooldown, immediate re-click): with the timestamp freshly
    // stamped (simulating an attempt that just dispatched), a second click is
    // inside the 1.5s window and is dropped. The very first click passes
    // because the field defaults to DateTime.MinValue.
    [Fact]
    public void RetryClick_SecondClickWithinCooldown_IsIgnored()
    {
        SetCartError(new CartLineError("sync_failed", "Error de sincronización", null));
        SetIsSyncing(false);

        var cut = RenderAside();
        SetLastRetryAttemptUtc(cut, DateTime.UtcNow);

        cut.Find("[data-testid='cart-retry-sync']").Click();

        _cartState.Verify(c => c.SyncCartWithServer(), Times.Never);
    }

    // Task 2.3 (cooldown, post-window): with the last attempt stamped 2s ago
    // (beyond the 1.5s window), the click dispatches the sync.
    [Fact]
    public void RetryClick_AfterCooldown_CallsSyncCartWithServer()
    {
        SetCartError(new CartLineError("sync_failed", "Error de sincronización", null));
        SetIsSyncing(false);

        var cut = RenderAside();
        SetLastRetryAttemptUtc(cut, DateTime.UtcNow.AddSeconds(-2));

        cut.Find("[data-testid='cart-retry-sync']").Click();

        _cartState.Verify(c => c.SyncCartWithServer(), Times.Once);
    }

    // Baseline for the default timestamp: the first ever click (field still
    // default DateTime.MinValue) passes the cooldown and dispatches the sync.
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
