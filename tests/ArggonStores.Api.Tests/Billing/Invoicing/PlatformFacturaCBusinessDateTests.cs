using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Infrastructure.Billing.Invoicing;

namespace ArggonStores.Tests.Billing.Invoicing;

public class PlatformFacturaCBusinessDateTests
{
    [Fact]
    public void ToArtDate_AroundUtcMidnight_UsesArtCalendar()
    {

        var utc = new DateTime(2026, 11, 10, 2, 30, 0, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(2026, 11, 9), PlatformFacturaCBusinessDate.ToArtDate(utc));
    }

    [Fact]
    public void IsWithinServiceWindow_RefusesOutside_NeverMutates()
    {
        var now = new DateTime(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc);
        var inside = new DateOnly(2026, 11, 15);
        var outside = new DateOnly(2026, 11, 1);
        Assert.True(PlatformFacturaCBusinessDate.IsWithinServiceWindow(inside, now, windowDays: 10));
        Assert.False(PlatformFacturaCBusinessDate.IsWithinServiceWindow(outside, now, windowDays: 10));
    }

    [Fact]
    public void IsWithinServiceWindow_Boundary_Exactly10Days_IsInside()
    {
        var now = new DateTime(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc);
        var exactly10 = new DateOnly(2026, 11, 10);
        Assert.True(PlatformFacturaCBusinessDate.IsWithinServiceWindow(exactly10, now, windowDays: 10));
    }

    [Fact]
    public void IsWithinServiceWindow_Boundary_Exactly11Days_IsOutside()
    {
        var now = new DateTime(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc);
        var exactly11 = new DateOnly(2026, 11, 9);
        Assert.False(PlatformFacturaCBusinessDate.IsWithinServiceWindow(exactly11, now, windowDays: 10));
    }

    [Fact]
    public void ComputeLeaseSeconds_SizesToBatch_OverConfiguredFloor()
    {
        var options = new BillingOptions
        {
            PlatformInvoicingLeaseSeconds = 300,
            PlatformInvoicingGatewayTimeoutSeconds = 30,
        };

        Assert.Equal(2310, PlatformSubscriptionInvoiceOutbox.ComputeLeaseSeconds(options, 25));

        Assert.Equal(300, PlatformSubscriptionInvoiceOutbox.ComputeLeaseSeconds(options, 1));
    }
}
