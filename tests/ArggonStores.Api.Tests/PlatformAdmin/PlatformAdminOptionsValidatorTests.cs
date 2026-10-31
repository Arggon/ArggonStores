using ArggonStores.Api.Auth.PlatformAdmin;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.PlatformAdmin;

/// <summary>A9 — startup refuses multi-tenant authority config (F12).</summary>
public class PlatformAdminOptionsValidatorTests
{
    private readonly PlatformAdminOptionsValidator _validator = new();

    [Theory]
    [InlineData("https://login.microsoftonline.com/common/v2.0")]
    [InlineData("https://login.microsoftonline.com/organizations")]
    [InlineData("https://login.microsoftonline.com/consumers/v2.0")]
    [InlineData("https://login.microsoftonline.com/common")]
    public void A9_MultiTenantAuthority_FailsValidation(string authority)
    {
        var options = new PlatformAdminOptions
        {
            Enabled = false,
            Authority = authority,
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f => f.Contains("single-tenant", StringComparison.OrdinalIgnoreCase)
                                               || f.Contains("/common", StringComparison.Ordinal));
    }

    [Fact]
    public void A9_SingleTenantAuthority_SucceedsWhenDisabled()
    {
        var options = new PlatformAdminOptions
        {
            Enabled = false,
            TenantId = "11111111-1111-1111-1111-111111111111",
            Authority = "https://login.microsoftonline.com/11111111-1111-1111-1111-111111111111/v2.0",
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Enabled_WithoutTenantAudienceGroup_Fails()
    {
        var options = new PlatformAdminOptions { Enabled = true };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f => f.Contains("TenantId", StringComparison.Ordinal));
        Assert.Contains(result.Failures!, f => f.Contains("Audience", StringComparison.Ordinal));
        Assert.Contains(result.Failures!, f => f.Contains("AdminGroupId", StringComparison.Ordinal));
    }

    [Fact]
    public void Enabled_WithSingleTenantPins_Succeeds()
    {
        var tid = "22222222-2222-2222-2222-222222222222";
        var options = new PlatformAdminOptions
        {
            Enabled = true,
            TenantId = tid,
            Audience = "api://arggonstores-platform-admin",
            AdminGroupId = "33333333-3333-3333-3333-333333333333",
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
        Assert.Equal($"https://login.microsoftonline.com/{tid}/v2.0", options.ResolveAuthority());
    }
}
