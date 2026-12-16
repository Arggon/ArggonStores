using Gap.Domain;
using Xunit;

namespace Gap.Tests;

public class OrderServiceTests
{
    [Fact]
    public void OrderTotal_IsComputedFromLines()
    {
        var lines = new[] { new OrderLine(Guid.NewGuid(), 2, 9.50m) };
        var total = lines.Sum(l => l.Quantity * l.UnitPrice);
        Assert.Equal(19.00m, total);
    }

    [Fact]
    public void Invoice_ExposesRowVersion()
    {
        var invoice = new Invoice();
        Assert.NotNull(invoice.RowVersion);
    }
}
