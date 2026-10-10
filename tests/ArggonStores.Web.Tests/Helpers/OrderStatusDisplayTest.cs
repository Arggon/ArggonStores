using ArggonStores.Web.Helpers;

namespace ArggonStores.Web.Tests.Helpers;

public class OrderStatusDisplayTest
{
    [Theory]
    [InlineData("Draft", "Borrador")]
    [InlineData("PendingPayment", "Pendiente de pago")]
    [InlineData("Paid", "Pagada")]
    [InlineData("Cancelled", "Anulada")]
    [InlineData("Failed", "Fallida")]
    [InlineData("Fulfilled", "Completada")]
    public void GetOrderStatusLabel_MapsEveryEcommerceOrderStatusValue(string status, string expected)
    {
        Assert.Equal(expected, OrderStatusDisplay.GetOrderStatusLabel(status));
    }

    [Theory]
    [InlineData("Pending", "Pendiente")]
    [InlineData("Authorized", "Autorizado")]
    [InlineData("Paid", "Pagado")]
    [InlineData("Failed", "Fallido")]
    [InlineData("Refunded", "Reembolsado")]
    [InlineData("Cancelled", "Anulado")]
    public void GetPaymentStatusLabel_MapsEveryPaymentStatusValue(string status, string expected)
    {
        Assert.Equal(expected, OrderStatusDisplay.GetPaymentStatusLabel(status));
    }

    [Theory]
    [InlineData("draft", "Borrador")]
    [InlineData("PENDINGPAYMENT", "Pendiente de pago")]
    public void GetOrderStatusLabel_IsCaseInsensitive(string status, string expected)
    {
        Assert.Equal(expected, OrderStatusDisplay.GetOrderStatusLabel(status));
    }

    [Theory]
    [InlineData("authorized", "Autorizado")]
    [InlineData("REFUNDED", "Reembolsado")]
    public void GetPaymentStatusLabel_IsCaseInsensitive(string status, string expected)
    {
        Assert.Equal(expected, OrderStatusDisplay.GetPaymentStatusLabel(status));
    }

    [Theory]
    [InlineData("Created")]
    [InlineData("SomethingNew")]
    public void GetOrderStatusLabel_UnknownValueFallsBackToRawString(string status)
    {
        Assert.Equal(status, OrderStatusDisplay.GetOrderStatusLabel(status));
    }

    [Theory]
    [InlineData("Processing")]
    [InlineData("SomethingNew")]
    public void GetPaymentStatusLabel_UnknownValueFallsBackToRawString(string status)
    {
        Assert.Equal(status, OrderStatusDisplay.GetPaymentStatusLabel(status));
    }

    [Fact]
    public void GetOrderStatusLabel_NullReturnsEmptyString()
    {
        Assert.Equal(string.Empty, OrderStatusDisplay.GetOrderStatusLabel(null));
    }

    [Fact]
    public void GetPaymentStatusLabel_NullReturnsEmptyString()
    {
        Assert.Equal(string.Empty, OrderStatusDisplay.GetPaymentStatusLabel(null));
    }

    // task-issue-60: PendingOrdersSidebar migrated its badge classes here so
    // labels and styling share one source of truth. task-primaryfixed-surface-sweep:
    // the Paid badge pairs bg-primary-fixed with on-primary-fixed (text-primary
    // read 3.73:1 on it — below the 4.5:1 text minimum for the text-xs badge).
    [Theory]
    [InlineData("Pending", "bg-secondary/10 text-secondary")]
    [InlineData("Paid", "bg-primary-fixed text-on-primary-fixed")]
    [InlineData("Refunded", "bg-surface-container text-on-surface-variant")]
    [InlineData("SomethingNew", "bg-surface-container text-on-surface-variant")]
    public void GetPaymentStatusBadgeClass_MapsKnownStatuses_AndNeutralFallback(string status, string expected)
    {
        Assert.Equal(expected, OrderStatusDisplay.GetPaymentStatusBadgeClass(status));
    }
}
