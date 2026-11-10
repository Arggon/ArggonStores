using ArggonStores.Api.Options;
using ArggonStores.Application.Billing;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.ApiOptions;

// Security P3 (#1267): the API re-validates Cors:AllowedOrigins (PUBLIC_ORIGIN lands in
// Cors__AllowedOrigins__0) and fails startup on a malformed origin in production-like envs.
public class CorsOriginOptionsValidatorTests
{
    private static ValidateOptionsResult Validate(string environment, params string[] origins) =>
        new CorsOriginOptionsValidator(new FakeHostEnvironment(environment))
            .Validate(Options.DefaultName, new CorsOriginOptions { AllowedOrigins = origins });

    [Fact]
    public void Production_ExactHttpsOrigins_AreValid()
    {
        var result = Validate(
            Environments.Production,
            "https://arggonstores.com",
            "https://lively-rock-0b3899b0f.7.azurestaticapps.net",
            "https://legacy.arggon.test:8443");

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Production_NoOrigins_IsLeftToTheCorsPolicyCheck()
    {
        Assert.True(Validate(Environments.Production).Succeeded);
    }

    [Theory]
    [InlineData("arggonstores.com")]
    [InlineData("http://arggonstores.com")]
    [InlineData("https://arggonstores.com/")]
    [InlineData("https://arggonstores.com/marketplace")]
    [InlineData("https://arggonstores.com?x=1")]
    [InlineData("https://arggonstores.com#x")]
    [InlineData("https://user@arggonstores.com")]
    [InlineData("https://arggonstores.com, https://other.example")]
    [InlineData("")]
    public void Production_MalformedOrigin_FailsWithItsIndex(string bad)
    {
        var result = Validate(Environments.Production, "https://arggonstores.com", bad);

        Assert.True(result.Failed);
        Assert.Contains("Cors:AllowedOrigins:1", result.FailureMessage);
    }

    [Fact]
    public void Staging_IsProductionLike()
    {
        Assert.True(Validate(Environments.Staging, "http://arggonstores.com").Failed);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void DevelopmentAndTesting_AreNotChecked(string environment)
    {
        Assert.True(Validate(environment, "http://localhost:5000/").Succeeded);
    }

    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "ArggonStores.Api.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
