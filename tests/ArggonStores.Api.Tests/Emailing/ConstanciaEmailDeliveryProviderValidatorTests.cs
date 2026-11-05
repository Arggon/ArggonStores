using ArggonStores.Application.Billing;
using ArggonStores.Infrastructure.Emailing;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Emailing;

public class ConstanciaEmailDeliveryProviderValidatorTests
{
    private static ConstanciaEmailDeliveryProviderValidator Create(string env, bool flagEnabled) =>
        new(
            new StubHostEnvironment(env),
            Options.Create(new BillingOptions { ConstanciaEmailDeliveryEnabled = flagEnabled }));

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void FlagOn_OffOrLog_FailsOutsideDevTesting(string env)
    {
        var v = Create(env, flagEnabled: true);
        Assert.True(v.Validate(null, new EmailOptions { Provider = EmailProvider.Off }).Failed);
        Assert.True(v.Validate(null, new EmailOptions { Provider = EmailProvider.Log }).Failed);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void FlagOn_OffOrLog_AllowedInDevTesting(string env)
    {
        var v = Create(env, flagEnabled: true);
        Assert.False(v.Validate(null, new EmailOptions { Provider = EmailProvider.Off }).Failed);
    }

    [Fact]
    public void FlagOff_OffProvider_AlwaysOk()
    {
        var v = Create("Production", flagEnabled: false);
        Assert.False(v.Validate(null, new EmailOptions { Provider = EmailProvider.Off }).Failed);
    }

    private sealed class StubHostEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "/";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
