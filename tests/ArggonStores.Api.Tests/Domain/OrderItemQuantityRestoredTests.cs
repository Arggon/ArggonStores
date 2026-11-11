using ArggonStores.Domain.Entities;

namespace ArggonStores.Tests.Domain;

public class OrderItemQuantityRestoredTests
{
    private static EcommerceOrderItem Line(decimal qty) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Leche", "1", 10m, qty, 0.21m, 10m * qty, 2m * qty, 12m * qty);

    [Fact]
    public void TryRecordRestoredQuantity_AdvancesLedger_UntilSoldQty()
    {
        var item = Line(5m);
        Assert.Equal(5m, item.RemainingRestorable);
        Assert.True(item.TryRecordRestoredQuantity(2m));
        Assert.Equal(2m, item.QuantityRestored);
        Assert.Equal(3m, item.RemainingRestorable);
        Assert.True(item.TryRecordRestoredQuantity(3m));
        Assert.Equal(5m, item.QuantityRestored);
        Assert.Equal(0m, item.RemainingRestorable);
        Assert.False(item.TryRecordRestoredQuantity(0.001m));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(6)]
    public void TryRecordRestoredQuantity_RejectsNonPositiveOrOverSold(decimal qty)
    {
        var item = Line(5m);
        Assert.False(item.TryRecordRestoredQuantity(qty));
        Assert.Equal(0m, item.QuantityRestored);
    }

    [Fact]
    public void MarkFullyRestored_SetsLedgerToSoldQty()
    {
        var item = Line(4m);
        item.TryRecordRestoredQuantity(1m);
        item.MarkFullyRestored();
        Assert.Equal(4m, item.QuantityRestored);
        Assert.Equal(0m, item.RemainingRestorable);
    }
}
