using ArggonStores.Application.Email;

namespace ArggonStores.Tests.Emailing;

public class EmailMetricsTests
{
    [Theory]
    [InlineData(null, "unknown")]
    [InlineData("", "unknown")]
    [InlineData("  ", "unknown")]
    [InlineData("no-email", "no-email")]
    [InlineData("provider-off", "provider-off")]
    [InlineData("provider-log", "provider-log")]
    [InlineData("start-failed", "start-failed")]
    [InlineData("not-allowlisted", "other")]
    public void BoundErrorCode_UsesAllowlist(string? input, string expected) =>
        Assert.Equal(expected, EmailMetrics.BoundErrorCode(input));

    [Fact]
    public void RecordRetried_DoesNotThrow()
    {
        EmailMetrics.RecordRetried("acuse-cancelacion", "http-429");
        EmailMetrics.RecordRetried("acuse-cancelacion", "weird-code");
    }
}
