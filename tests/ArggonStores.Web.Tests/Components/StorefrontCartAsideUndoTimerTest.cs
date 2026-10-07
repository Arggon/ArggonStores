using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// StorefrontCartAside undo-offer expiry timer (task-issue-28): the timer's
/// dismissal must be gated on the offer's identity, so a stale expiry that
/// fires after a NEWER offer was created cannot discard it (the race window
/// between the state creating a replacement snapshot and the aside re-arming
/// the timer). The clock is a <see cref="FakeTimeProvider"/> (same pattern as
/// ToastServiceTest) so the 8s window is fully deterministic.
/// </summary>
public class StorefrontCartAsideUndoTimerTest : BunitContext
{
    private static readonly TimeSpan UndoOfferTimeout = TimeSpan.FromSeconds(8);

    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly Mock<ICustomerSessionState> _customerSession = new();
    private readonly FakeTimeProvider _time = new();
    private StorefrontRemovedLineSnapshot? _pendingUndo;

    public StorefrontCartAsideUndoTimerTest()
    {
        _cartState.Setup(c => c.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTotal()).Returns(0m);
        _cartState.Setup(c => c.AreTaxesEnabled).Returns(true); _cartState.Setup(c => c.GetTotal()).Returns(0m);
        _cartState.Setup(c => c.PendingUndo).Returns(() => _pendingUndo);
        _cartState.Setup(c => c.UndoRemoveAsync()).Returns(Task.CompletedTask);

        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_customerSession.Object);
    }

    private IRenderedComponent<StorefrontCartAside> RenderAsideWithOffer(StorefrontRemovedLineSnapshot offer)
    {
        _pendingUndo = offer;
        return Render<StorefrontCartAside>(p =>
        {
            p.Add(c => c.CurrencySymbol, "$");
            p.Add(c => c.TimeProvider, _time);
        });
    }

    private static StorefrontRemovedLineSnapshot MakeOffer(Guid productId) =>
        new(productId, "Manzanas", 1m, CartItem.UnitTypeUnit, 10m, 0m);

    // Task-issue-28: on expiry the timer must dismiss THE OFFER IT CAPTURED
    // via the identity-gated overload — never the ungated parameterless
    // dismissal, which would clear whatever offer happens to be current.
    [Fact]
    public async Task TimerExpiry_DismissesCapturedOffer_ThroughGatedOverload()
    {
        var offer = MakeOffer(Guid.NewGuid());
        var cut = RenderAsideWithOffer(offer);

        _time.Advance(UndoOfferTimeout);
        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.DismissPendingUndo(offer), Times.Once));
        _cartState.Verify(c => c.DismissPendingUndo(), Times.Never);
    }

    // Task-issue-28, the race itself: the previous offer's 8s window has all
    // but elapsed when a newer removal replaces it (the aside re-arms the
    // timer for the new offer). The old timer's expiry — even one that had
    // already fired past its delay — must not discard the newer offer, and
    // the new offer keeps its full fresh window.
    [Fact]
    public async Task TimerExpiry_AfterNewerOfferReplacedOld_DiscardsOnlyTheNewOffer()
    {
        var oldOffer = MakeOffer(Guid.NewGuid());
        var cut = RenderAsideWithOffer(oldOffer);

        // One tick before the original expiry, a new removal creates offer B
        // and the lifecycle notification re-arms the timer for it.
        _time.Advance(UndoOfferTimeout - TimeSpan.FromSeconds(0.5));
        var newOffer = MakeOffer(Guid.NewGuid());
        _pendingUndo = newOffer;
        _cartState.Raise(c => c.OnPendingUndoChanged += null);

        // The new offer's fresh window elapses: only it is dismissed, and the
        // stale ungated path is never taken.
        _time.Advance(UndoOfferTimeout);
        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.DismissPendingUndo(newOffer), Times.Once));
        _cartState.Verify(c => c.DismissPendingUndo(oldOffer), Times.Never);
        _cartState.Verify(c => c.DismissPendingUndo(), Times.Never);
    }
}
