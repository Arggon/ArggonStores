namespace ArggonStores.Web.Tests.Services;








public class PosCartLiveRegionAnnouncerTest
{
    [Fact]
    public void CountIncrease_ComposesTheSharedCartSizeMessage_WithTheNewTotal()
    {
        var message = PosCartLiveRegionAnnouncer.ComputeStatusMessage(
            previousCount: 1, previousTotal: 3.99m,
            newCount: 2, newTotal: 7.98m,
            newTotalDisplay: "$7,98");

        Assert.Equal("Carrito: 2 artículos. Total: $7,98.", message);
    }

    [Fact]
    public void FirstItem_SingularCountMessage_WithTheNewTotal()
    {
        var message = PosCartLiveRegionAnnouncer.ComputeStatusMessage(
            previousCount: 0, previousTotal: 0m,
            newCount: 1, newTotal: 3.99m,
            newTotalDisplay: "$3,99");

        Assert.Equal("Carrito: 1 artículo. Total: $3,99.", message);
    }

    [Fact]
    public void CountDecrease_AboveZero_ComposesTheSharedRemovalMessage_WithTheNewTotal()
    {
        var message = PosCartLiveRegionAnnouncer.ComputeStatusMessage(
            previousCount: 3, previousTotal: 20m,
            newCount: 2, newTotal: 15m,
            newTotalDisplay: "$15,00");

        Assert.Equal("Artículo eliminado del carrito. Total: $15,00.", message);
    }

    [Fact]
    public void CountReachingZero_AnnouncesTheEmptyCart_WithoutATotalSuffix()
    {


        var message = PosCartLiveRegionAnnouncer.ComputeStatusMessage(
            previousCount: 2, previousTotal: 10m,
            newCount: 0, newTotal: 0m,
            newTotalDisplay: "$0,00");

        Assert.Equal(PosCartLiveRegionAnnouncer.CartEmptyMessage, message);
    }

    [Fact]
    public void SameCountWithChangedTotal_AnnouncesTheSharedQuantityUpdate_WithTheNewTotal()
    {
        var message = PosCartLiveRegionAnnouncer.ComputeStatusMessage(
            previousCount: 2, previousTotal: 6m,
            newCount: 2, newTotal: 9m,
            newTotalDisplay: "$9,00");

        Assert.Equal("Cantidad actualizada. Total: $9,00.", message);
    }

    [Fact]
    public void SameCountWithSameTotal_AnnouncesNothing()
    {


        var message = PosCartLiveRegionAnnouncer.ComputeStatusMessage(
            previousCount: 2, previousTotal: 6m,
            newCount: 2, newTotal: 6m,
            newTotalDisplay: "$6,00");

        Assert.Equal(string.Empty, message);
    }

    [Fact]
    public void EmptyToEmpty_AnnouncesNothing()
    {
        var message = PosCartLiveRegionAnnouncer.ComputeStatusMessage(
            previousCount: 0, previousTotal: 0m,
            newCount: 0, newTotal: 0m,
            newTotalDisplay: "$0,00");

        Assert.Equal(string.Empty, message);
    }
}
