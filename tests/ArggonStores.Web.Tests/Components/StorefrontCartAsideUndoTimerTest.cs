using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Components;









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






    [Fact]
    public async Task TimerExpiry_AfterNewerOfferReplacedOld_DiscardsOnlyTheNewOffer()
    {
        var oldOffer = MakeOffer(Guid.NewGuid());
        var cut = RenderAsideWithOffer(oldOffer);



        _time.Advance(UndoOfferTimeout - TimeSpan.FromSeconds(0.5));
        var newOffer = MakeOffer(Guid.NewGuid());
        _pendingUndo = newOffer;
        _cartState.Raise(c => c.OnPendingUndoChanged += null);



        _time.Advance(UndoOfferTimeout);
        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.DismissPendingUndo(newOffer), Times.Once));
        _cartState.Verify(c => c.DismissPendingUndo(oldOffer), Times.Never);
        _cartState.Verify(c => c.DismissPendingUndo(), Times.Never);
    }
}
