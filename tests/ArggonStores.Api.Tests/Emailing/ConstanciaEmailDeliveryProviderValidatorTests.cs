using ArggonStores.Application.Billing;
using ArggonStores.Infrastructure.Emailing;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Emailing;

public class ConstanciaEmailDeliveryProviderValidatorTests
{
    private static ConstanciaEmailDeliveryProviderValidator Create(
        string env,
        bool acuseEnabled = false,
        bool constanciaEnabled = false) =>
        new(
            new StubHostEnvironment(env),
            Options.Create(new BillingOptions
            {
                AcuseEmailDeliveryEnabled = acuseEnabled,
                ConstanciaEmailDeliveryEnabled = constanciaEnabled
            }));

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void AcuseFlagOn_OffOrLog_FailsOutsideDevTesting(string env)
    {
        var v = Create(env, acuseEnabled: true);
        Assert.True(v.Validate(null, new EmailOptions { Provider = EmailProvider.Off }).Failed);
        Assert.True(v.Validate(null, new EmailOptions { Provider = EmailProvider.Log }).Failed);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void ConstanciaFlagOn_OffOrLog_FailsOutsideDevTesting(string env)
    {
        var v = Create(env, constanciaEnabled: true);
        Assert.True(v.Validate(null, new EmailOptions { Provider = EmailProvider.Off }).Failed);
        Assert.True(v.Validate(null, new EmailOptions { Provider = EmailProvider.Log }).Failed);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void AcuseFlagOn_OffOrLog_AllowedInDevTesting(string env)
    {
        var v = Create(env, acuseEnabled: true);
        Assert.False(v.Validate(null, new EmailOptions { Provider = EmailProvider.Off }).Failed);
    }

    [Fact]
    public void BothFlagsOff_OffProvider_AlwaysOk()
    {
        var v = Create("Production");
        Assert.False(v.Validate(null, new EmailOptions { Provider = EmailProvider.Off }).Failed);
    }

    [Fact]
    public void AcuseOn_ConstanciaOff_FailsInProduction_WithAcuseFlagNamed()
    {
        var v = Create("Production", acuseEnabled: true, constanciaEnabled: false);
        var result = v.Validate(null, new EmailOptions { Provider = EmailProvider.Off });
        Assert.True(result.Failed);
        Assert.Contains("AcuseEmailDeliveryEnabled=true", string.Join(' ', result.Failures), StringComparison.Ordinal);
        Assert.DoesNotContain("ConstanciaEmailDeliveryEnabled=true", string.Join(' ', result.Failures), StringComparison.Ordinal);
    }

    [Fact]
    public void AcuseOff_ConstanciaOn_FailsInProduction_WithConstanciaFlagNamed()
    {
        var v = Create("Production", acuseEnabled: false, constanciaEnabled: true);
        var result = v.Validate(null, new EmailOptions { Provider = EmailProvider.Off });
        Assert.True(result.Failed);
        Assert.Contains("ConstanciaEmailDeliveryEnabled=true", string.Join(' ', result.Failures), StringComparison.Ordinal);
        Assert.DoesNotContain("AcuseEmailDeliveryEnabled=true", string.Join(' ', result.Failures), StringComparison.Ordinal);
    }

    private sealed class StubHostEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "/";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
