using ArggonStores.Web.Components.Billing;

namespace ArggonStores.Web.Tests.Components.Billing;

/// <summary>
/// Security P2 on #1020: ConsumerRightsStrip hrefs are a strict allowlist of the
/// known internal baja/arrepentimiento defaults. Soft "local relative" filters
/// still accept lookalikes like /\evil.com and %5C / %2F encodings.
/// </summary>
public class ConsumerRightsStripHrefTests
{
    private const string DefaultBaja = "/inventory/subscription?view=baja";
    private const string DefaultArrep = "/inventory/subscription?view=arrepentimiento";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_FallsBackToDefault(string? value)
    {
        Assert.Equal(DefaultBaja, ConsumerRightsStrip.AllowlistedOrDefault(value, DefaultBaja));
        Assert.Equal(DefaultArrep, ConsumerRightsStrip.AllowlistedOrDefault(value, DefaultArrep));
    }

    [Fact]
    public void KnownDefaults_PassThrough()
    {
        Assert.Equal(DefaultBaja, ConsumerRightsStrip.AllowlistedOrDefault(DefaultBaja, DefaultBaja));
        Assert.Equal(DefaultArrep, ConsumerRightsStrip.AllowlistedOrDefault(DefaultArrep, DefaultArrep));
    }

    [Theory]
    [InlineData("/\\evil.com")]
    [InlineData("/\tevil")]
    [InlineData("/\nevil")]
    [InlineData("/%5Cevil.com")]
    [InlineData("/%2Fevil.com")]
    [InlineData("//evil.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://evil.com")]
    [InlineData("/inventory/subscription?view=other")]
    [InlineData("/inventory/subscription?view=baja ")]
    [InlineData(" /inventory/subscription?view=baja")]
    public void RejectedLookalikes_FallBack(string value)
    {
        Assert.Equal(DefaultBaja, ConsumerRightsStrip.AllowlistedOrDefault(value, DefaultBaja));
        Assert.Equal(DefaultArrep, ConsumerRightsStrip.AllowlistedOrDefault(value, DefaultArrep));
    }
}
