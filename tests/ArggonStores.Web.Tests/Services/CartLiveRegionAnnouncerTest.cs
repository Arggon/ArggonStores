using ArggonStores.Web.Services;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Pure announcement logic for the StorefrontCartAside live region (OpenSpec
/// structured-error-codes-cart-stock-rejections, task 4.2). No DOM required:
/// the helper diffs cart state transitions without rendering anything.
/// </summary>
public class CartLiveRegionAnnouncerTest
{
    private static CartLineError InsufficientStock(decimal? serverQuantity = null) =>
        new(Code: "insufficient-stock",
            DisplayMessage: "No hay suficiente stock disponible para este producto.",
            ServerQuantity: serverQuantity);

    private static readonly Guid ProductId = Guid.NewGuid();

    [Fact]
    public void ReplacedError_WithUnchangedCount_IsAnnounced()
    {
        var previous = new Dictionary<Guid, CartLineError> { [ProductId] = InsufficientStock(serverQuantity: 1m) };
        var replaced = new Dictionary<Guid, CartLineError> { [ProductId] = InsufficientStock(serverQuantity: 2m) };

        var (status, alert) = CartLiveRegionAnnouncer.ComputeLiveMessages(1, previous, 1, replaced);

        Assert.Equal(InsufficientStock().DisplayMessage, alert);
        Assert.Equal(CartLiveRegionAnnouncer.QuantityUpdatedMessage, status);
    }

    [Fact]
    public void SameKeySameContentError_WithUnchangedCount_IsNotAnnounced()
    {
        var previous = new Dictionary<Guid, CartLineError> { [ProductId] = InsufficientStock() };
        var same = new Dictionary<Guid, CartLineError> { [ProductId] = InsufficientStock() };

        var (status, alert) = CartLiveRegionAnnouncer.ComputeLiveMessages(1, previous, 1, same);

        Assert.Equal(string.Empty, alert);
        Assert.Equal(string.Empty, status);
    }

    [Fact]
    public void CountUnchangedQuantityEdit_ProducesNoQuantityUpdateAnnouncement()
    {
        var (status, alert) = CartLiveRegionAnnouncer.ComputeLiveMessages(
            2, new Dictionary<Guid, CartLineError>(), 2, new Dictionary<Guid, CartLineError>());

        Assert.Equal(string.Empty, status);
        Assert.Equal(string.Empty, alert);
    }

    [Fact]
    public void CountUnchangedWithErrorCleared_StillAnnouncesQuantityUpdate()
    {
        var previous = new Dictionary<Guid, CartLineError> { [ProductId] = InsufficientStock() };

        var (status, alert) = CartLiveRegionAnnouncer.ComputeLiveMessages(
            1, previous, 1, new Dictionary<Guid, CartLineError>());

        Assert.Equal(CartLiveRegionAnnouncer.QuantityUpdatedMessage, status);
        Assert.Equal(string.Empty, alert);
    }

    [Fact]
    public void NewError_IsAnnouncedAssertively()
    {
        var (status, alert) = CartLiveRegionAnnouncer.ComputeLiveMessages(
            1, new Dictionary<Guid, CartLineError>(), 1,
            new Dictionary<Guid, CartLineError> { [ProductId] = InsufficientStock(serverQuantity: 2m) });

        Assert.Equal(InsufficientStock().DisplayMessage, alert);
        Assert.Equal(CartLiveRegionAnnouncer.QuantityUpdatedMessage, status);
    }

    [Fact]
    public void ItemAdded_AnnouncesNewCartCount_NotToastText()
    {
        var (status, alert) = CartLiveRegionAnnouncer.ComputeLiveMessages(
            1, new Dictionary<Guid, CartLineError>(), 2, new Dictionary<Guid, CartLineError>());

        Assert.Equal("Carrito: 2 artículos.", status);
        Assert.DoesNotContain("Producto agregado al carrito", status);
        Assert.Equal(string.Empty, alert);
    }

    [Fact]
    public void FirstItemAdded_UsesSingularCountAnnouncement()
    {
        var (status, alert) = CartLiveRegionAnnouncer.ComputeLiveMessages(
            0, new Dictionary<Guid, CartLineError>(), 1, new Dictionary<Guid, CartLineError>());

        Assert.Equal("Carrito: 1 artículo.", status);
        Assert.Equal(string.Empty, alert);
    }

    [Fact]
    public void ItemRemoved_ProducesRemovedAnnouncement()
    {
        var (status, alert) = CartLiveRegionAnnouncer.ComputeLiveMessages(
            1, new Dictionary<Guid, CartLineError>(), 0, new Dictionary<Guid, CartLineError>());

        Assert.Equal(CartLiveRegionAnnouncer.RemovedMessage, status);
        Assert.Equal(string.Empty, alert);
    }

    [Fact]
    public void RemovedError_WithUnchangedCount_IsNotAnnouncedAsAlert()
    {
        var previous = new Dictionary<Guid, CartLineError> { [ProductId] = InsufficientStock() };

        var (status, alert) = CartLiveRegionAnnouncer.ComputeLiveMessages(
            1, previous, 1, new Dictionary<Guid, CartLineError>());

        Assert.Equal(string.Empty, alert);
        Assert.Equal(CartLiveRegionAnnouncer.QuantityUpdatedMessage, status);
    }

    [Fact]
    public void PartiallyRemovedErrors_WithUnchangedCount_StillAnnounceQuantityUpdate()
    {
        var otherId = Guid.NewGuid();
        var previous = new Dictionary<Guid, CartLineError>
        {
            [ProductId] = InsufficientStock(),
            [otherId] = InsufficientStock(),
        };
        var remaining = new Dictionary<Guid, CartLineError> { [otherId] = InsufficientStock() };

        var (status, alert) = CartLiveRegionAnnouncer.ComputeLiveMessages(2, previous, 2, remaining);

        Assert.Equal(string.Empty, alert);
        Assert.Equal(CartLiveRegionAnnouncer.QuantityUpdatedMessage, status);
    }

    [Fact]
    public void RemovedErrorReplacedByNewKey_WithUnchangedCount_AnnouncesNewError()
    {
        var otherId = Guid.NewGuid();
        var previous = new Dictionary<Guid, CartLineError> { [ProductId] = InsufficientStock() };
        var replaced = new Dictionary<Guid, CartLineError> { [otherId] = InsufficientStock() };

        var (status, alert) = CartLiveRegionAnnouncer.ComputeLiveMessages(1, previous, 1, replaced);

        Assert.Equal(InsufficientStock().DisplayMessage, alert);
        Assert.Equal(CartLiveRegionAnnouncer.QuantityUpdatedMessage, status);
    }
}
