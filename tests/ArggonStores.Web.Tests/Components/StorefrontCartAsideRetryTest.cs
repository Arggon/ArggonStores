using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Components;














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


    [Fact]
    public void RetryButton_DisabledWhileSyncing()
    {
        SetCartError(new CartLineError("sync_failed", "Error de sincronización", null));
        SetIsSyncing(true);

        var cut = RenderAside();

        var button = cut.Find("[data-testid='cart-retry-sync']");
        Assert.NotNull(button.GetAttribute("disabled"));
    }


    [Fact]
    public void RetryButton_EnabledWhenNotSyncing()
    {
        SetCartError(new CartLineError("sync_failed", "Error de sincronización", null));
        SetIsSyncing(false);

        var cut = RenderAside();

        var button = cut.Find("[data-testid='cart-retry-sync']");
        Assert.Null(button.GetAttribute("disabled"));
    }



    [Fact]
    public async Task RetryClick_WhileSyncing_DoesNotCallSyncCartWithServer()
    {
        SetCartError(new CartLineError("sync_failed", "Error de sincronización", null));
        SetIsSyncing(true);

        var cut = RenderAside();

        cut.Find("[data-testid='cart-retry-sync']").Click();
        await Task.Delay(1);

        _cartState.Verify(c => c.SyncCartWithServer(), Times.Never);
    }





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
