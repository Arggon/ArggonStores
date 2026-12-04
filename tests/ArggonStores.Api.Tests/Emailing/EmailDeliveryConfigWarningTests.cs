using ArggonStores.Api.Options;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Emailing;

public class EmailDeliveryConfigWarningTests
{
    private static IConfiguration Config(params (string Key, string? Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build();

    [Fact]
    public void FlagsOff_ReturnsNull()
    {
        var gap = EmailDeliveryConfigWarning.Find(Config(
            ("Email:Provider", "Off"),
            ("Billing:AcuseEmailDeliveryEnabled", "false"),
            ("Billing:ConstanciaEmailDeliveryEnabled", "false")));

        Assert.Null(gap);
    }

    [Fact]
    public void AcuseOn_ProviderOffAndNoFromAddress_NamesProviderAndFromAddress()
    {
        var gap = EmailDeliveryConfigWarning.Find(Config(
            ("Email:Provider", "Off"),
            ("Billing:AcuseEmailDeliveryEnabled", "true")));

        Assert.NotNull(gap);
        Assert.Equal(["Billing:AcuseEmailDeliveryEnabled"], gap.EnabledFlags);
        Assert.Equal(["Email:Provider", "Email:FromAddress"], gap.MissingKeys);
    }

    [Fact]
    public void ProviderMissing_IsReportedAsMissing()
    {
        var gap = EmailDeliveryConfigWarning.Find(Config(
            ("Email:FromAddress", "noreply@example.test"),
            ("Billing:ConstanciaEmailDeliveryEnabled", "true")));

        Assert.NotNull(gap);
        Assert.Equal(["Billing:ConstanciaEmailDeliveryEnabled"], gap.EnabledFlags);
        Assert.Equal(["Email:Provider"], gap.MissingKeys);
    }

    [Fact]
    public void SmtpProviderWithFromAddress_ReturnsNull()
    {
        var gap = EmailDeliveryConfigWarning.Find(Config(
            ("Email:Provider", "Smtp"),
            ("Email:FromAddress", "noreply@example.test"),
            ("Billing:ConstanciaEmailDeliveryEnabled", "true")));

        Assert.Null(gap);
    }
}
