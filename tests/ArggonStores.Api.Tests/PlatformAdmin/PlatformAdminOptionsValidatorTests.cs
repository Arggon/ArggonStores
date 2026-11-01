using ArggonStores.Api.Auth.PlatformAdmin;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.PlatformAdmin;

/// <summary>A9 — startup refuses multi-tenant authority config (F12); GroupId GUID pin (#1101); AuthenticationContext (P3-1).</summary>
public class PlatformAdminOptionsValidatorTests
{
    private static PlatformAdminOptionsValidator ValidatorFor(string environmentName) =>
        new(new StubHostEnvironment(environmentName));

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

        var result = ValidatorFor("Production").Validate(Options.DefaultName, options);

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

        var result = ValidatorFor("Production").Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Enabled_WithoutTenantAudienceGroup_Fails()
    {
        var options = new PlatformAdminOptions { Enabled = true };

        var result = ValidatorFor("Production").Validate(Options.DefaultName, options);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f => f.Contains("TenantId", StringComparison.Ordinal));
        Assert.Contains(result.Failures!, f => f.Contains("Audience", StringComparison.Ordinal));
        Assert.Contains(result.Failures!, f => f.Contains("GroupId", StringComparison.Ordinal));
    }

    [Fact]
    public void Enabled_WithDisplayNameGroupId_Fails()
    {
        var tid = "22222222-2222-2222-2222-222222222222";
        var options = new PlatformAdminOptions
        {
            Enabled = true,
            TenantId = tid,
            Audience = "api://arggonstores-platform-admin",
            GroupId = "Platform Admins",
        };

        var result = ValidatorFor("Production").Validate(Options.DefaultName, options);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f => f.Contains("GroupId", StringComparison.Ordinal)
                                               && f.Contains("GUID", StringComparison.OrdinalIgnoreCase));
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
            GroupId = "33333333-3333-3333-3333-333333333333",
            AuthenticationContext = PlatformAdminAuthDefaults.PlaceholderAuthenticationContext,
        };

        var result = ValidatorFor("Production").Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
        Assert.Equal($"https://login.microsoftonline.com/{tid}/v2.0", options.ResolveAuthority());
    }

    [Fact]
    public void Enabled_Production_EmptyAuthenticationContext_Fails()
    {
        var tid = "22222222-2222-2222-2222-222222222222";
        var options = new PlatformAdminOptions
        {
            Enabled = true,
            TenantId = tid,
            Audience = "api://arggonstores-platform-admin",
            GroupId = "33333333-3333-3333-3333-333333333333",
            AuthenticationContext = "",
        };

        var result = ValidatorFor("Production").Validate(Options.DefaultName, options);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f => f.Contains("AuthenticationContext", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void Enabled_DevOrTesting_EmptyAuthenticationContext_Succeeds(string environmentName)
    {
        var tid = "22222222-2222-2222-2222-222222222222";
        var options = new PlatformAdminOptions
        {
            Enabled = true,
            TenantId = tid,
            Audience = "api://arggonstores-platform-admin",
            GroupId = "33333333-3333-3333-3333-333333333333",
            AuthenticationContext = "",
        };

        var result = ValidatorFor(environmentName).Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
    }


    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AuthFailureLimit_ZeroOrNegative_Fails(int limit)
    {
        var options = new PlatformAdminOptions
        {
            Enabled = false,
            AuthFailureLimit = limit,
        };

        var result = ValidatorFor("Production").Validate(Options.DefaultName, options);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f => f.Contains("AuthFailureLimit", StringComparison.Ordinal));
    }

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "ArggonStores.Tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
