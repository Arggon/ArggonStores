using ArggonStores.Api.Options;
using ArggonStores.Application.Billing;

namespace ArggonStores.Tests.Billing.Invoicing;

public class BillingOptionsCbteFchWindowValidatorTests
{
    private readonly BillingOptionsValidator _validator = new();

    [Fact]
    public void PlatformInvoicingCbteFchServiceWindowDays_10_IsAccepted()
    {
        var result = _validator.Validate(
            null,
            new BillingOptions { PlatformInvoicingCbteFchServiceWindowDays = 10 });
        Assert.True(result.Succeeded);
    }

    [Fact]
    public void PlatformInvoicingCbteFchServiceWindowDays_11_IsRejected()
    {
        var result = _validator.Validate(
            null,
            new BillingOptions { PlatformInvoicingCbteFchServiceWindowDays = 11 });
        Assert.True(result.Failed);
        Assert.Contains(
            result.Failures!,
            f => f.Contains("PlatformInvoicingCbteFchServiceWindowDays", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void PlatformInvoicingCbteFchServiceWindowDays_BelowOne_IsRejected(int days)
    {
        var result = _validator.Validate(
            null,
            new BillingOptions { PlatformInvoicingCbteFchServiceWindowDays = days });
        Assert.True(result.Failed);
    }

    [Fact]
    public void PlatformInvoicingCbteFchServiceWindowDays_1_IsAccepted()
    {
        var result = _validator.Validate(
            null,
            new BillingOptions { PlatformInvoicingCbteFchServiceWindowDays = 1 });
        Assert.True(result.Succeeded);
    }
}
