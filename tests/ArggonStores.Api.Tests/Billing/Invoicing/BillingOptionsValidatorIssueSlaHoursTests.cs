using ArggonStores.Api.Options;
using ArggonStores.Application.Billing;

namespace ArggonStores.Tests.Billing.Invoicing;

public sealed class BillingOptionsValidatorIssueSlaHoursTests
{
    private readonly BillingOptionsValidator _v = new();

    [Theory]
    [InlineData(1)]
    [InlineData(24)]
    [InlineData(168)]
    public void IssueSlaHours_InRange_IsAccepted(int hours)
    {
        var o = new BillingOptions { PlatformInvoicingIssueSlaHours = hours };
        Assert.False(_v.Validate(null, o).Failed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(169)]
    public void IssueSlaHours_OutOfRange_IsRejected(int hours)
    {
        var o = new BillingOptions { PlatformInvoicingIssueSlaHours = hours };
        var result = _v.Validate(null, o);
        Assert.True(result.Failed);
        Assert.Contains("PlatformInvoicingIssueSlaHours", result.FailureMessage, StringComparison.Ordinal);
        Assert.Contains("1 and 168", result.FailureMessage, StringComparison.Ordinal);
    }
}
