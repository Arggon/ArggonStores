using ArggonStores.Api.Options;
using ArggonStores.Application.Privacy;
using ArggonStores.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.ApiOptions;

public class InternationalTransferOptionsValidatorTests
{
    private static string[] FailuresOf(Action<InternationalTransferOptions> configure)
    {
        var options = new InternationalTransferOptions();
        configure(options);
        var result = new InternationalTransferOptionsValidator().Validate(Options.DefaultName, options);
        return result.Succeeded ? [] : result.Failures!.ToArray();
    }

    [Fact]
    public void Validate_Defaults_AreValid()
    {
        Assert.Empty(FailuresOf(_ => { }));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EnabledWithABlankProvider_FailsNamingTheKey(string provider)
    {
        var failures = FailuresOf(options => options.Provider = provider);

        var failure = Assert.Single(failures);
        Assert.Contains("Privacy:InternationalTransfer:Provider", failure);
        Assert.Contains("must not be empty", failure);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EnabledWithABlankCountry_FailsNamingTheKey(string country)
    {
        var failures = FailuresOf(options => options.Country = country);

        Assert.Contains(failures, failure => failure.Contains("Privacy:InternationalTransfer:Country"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EnabledWithABlankTextVersion_FailsNamingTheKey(string textVersion)
    {
        var failures = FailuresOf(options => options.TextVersion = textVersion);

        Assert.Contains(failures, failure => failure.Contains("Privacy:InternationalTransfer:TextVersion"));
    }

    [Fact]
    public void Validate_EveryBlankValue_IsReportedAtOnce()
    {
        var failures = FailuresOf(options =>
        {
            options.Provider = " ";
            options.Country = " ";
            options.TextVersion = " ";
        });

        Assert.Equal(3, failures.Length);
    }

    [Fact]
    public void Validate_EnabledWithOverlongValues_Fails()
    {
        var failures = FailuresOf(options =>
        {
            options.Provider = new string('p', DataTransferConsent.ProviderMaxLength + 1);
            options.Country = new string('c', DataTransferConsent.CountryMaxLength + 1);
            options.TextVersion = new string('v', DataTransferConsent.TextVersionMaxLength + 1);
        });

        Assert.Equal(3, failures.Length);
        Assert.All(failures, failure => Assert.Contains("must be at most", failure));
    }

    [Theory]
    [InlineData("{Provider}")]
    [InlineData("Hostinger {Country}")]
    public void Validate_EnabledWithAValueHoldingAPlaceholder_Fails(string provider)
    {
        var failures = FailuresOf(options => options.Provider = provider);

        Assert.Contains(failures, failure => failure.Contains("placeholders"));
    }

    [Theory]
    [InlineData("\u0001")]
    [InlineData("Bra\tsil")]
    [InlineData("Brasil\u0001")]
    public void Validate_EnabledWithAValueHoldingAControlCharacter_Fails(string country)
    {
        var failures = FailuresOf(options => options.Country = country);

        Assert.Contains(failures, failure => failure.Contains("control characters"));
    }

    [Fact]
    public void Validate_Disabled_SkipsTheValues()
    {
        var failures = FailuresOf(options =>
        {
            options.Enabled = false;
            options.Provider = "{Provider}\u0001";
            options.Country = " ";
            options.TextVersion = new string('v', 500);
        });

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData(" Hostinger International Ltd. ", " Brasil ", " 2026-12-11 ")]
    [InlineData("Acme Hosting S.A.", "Chile", "2027-01-01")]
    public void Validate_SensibleValues_Pass(string provider, string country, string textVersion)
    {
        var failures = FailuresOf(options =>
        {
            options.Provider = provider;
            options.Country = country;
            options.TextVersion = textVersion;
        });

        Assert.Empty(failures);
    }
}

public class InternationalTransferOptionsRegistrationTests
{
    private const string Section = "Privacy:InternationalTransfer";

    private static ServiceProvider BuildProvider(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        InternationalTransferOptionsRegistration.AddInternationalTransferOptions(services, configuration);
        return services.BuildServiceProvider();
    }

    private static OptionsValidationException ValidationOf(Action validate)
    {
        var ex = Assert.ThrowsAny<Exception>(validate);

        var validation = ex as OptionsValidationException
            ?? (ex as AggregateException)?.InnerExceptions.OfType<OptionsValidationException>().FirstOrDefault();
        Assert.NotNull(validation);
        return validation!;
    }

    [Fact]
    public void Absent_BindsEnabledWithTheHostedServiceValues_AndPassesStartupValidation()
    {
        using var provider = BuildProvider([]);

        provider.GetRequiredService<IStartupValidator>().Validate();
        var options = provider.GetRequiredService<IOptions<InternationalTransferOptions>>().Value;

        Assert.True(options.Enabled);
        Assert.Equal("Hostinger International Ltd.", options.Provider);
        Assert.Equal("Brasil", options.Country);
        Assert.Equal("2026-12-11", options.TextVersion);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("False", false)]
    [InlineData(" false ", false)]
    public void BooleanValues_AnyCase_Bind(string value, bool expected)
    {
        using var provider = BuildProvider(new Dictionary<string, string?> { [Section + ":Enabled"] = value });

        provider.GetRequiredService<IStartupValidator>().Validate();

        Assert.Equal(expected, provider.GetRequiredService<IOptions<InternationalTransferOptions>>().Value.Enabled);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("1")]
    [InlineData("yes")]
    [InlineData("\"true\"")]
    [InlineData("off")]
    public void MalformedEnabled_FailsStartupValidation_NamingOnlyTheKey(string value)
    {
        using var provider = BuildProvider(new Dictionary<string, string?> { [Section + ":Enabled"] = value });

        var validation = ValidationOf(() => provider.GetRequiredService<IStartupValidator>().Validate());

        Assert.Equal(typeof(InternationalTransferOptions), validation.OptionsType);
        Assert.Equal(InternationalTransferOptionsRegistration.InvalidEnabledMessage, Assert.Single(validation.Failures));
        Assert.Contains(Section + ":Enabled", validation.Message);
        Assert.Contains("Privacy__InternationalTransfer__Enabled", validation.Message);
    }

    [Fact]
    public void EnabledWithABlankProvider_FailsStartupValidation()
    {
        using var provider = BuildProvider(new Dictionary<string, string?>
        {
            [Section + ":Enabled"] = "true",
            [Section + ":Provider"] = " "
        });

        var validation = ValidationOf(() => provider.GetRequiredService<IStartupValidator>().Validate());

        Assert.Contains(validation.Failures, f => f.Contains(Section + ":Provider"));
    }

    [Fact]
    public void DisabledWithBlankValues_PassesStartupValidation()
    {
        using var provider = BuildProvider(new Dictionary<string, string?>
        {
            [Section + ":Enabled"] = "false",
            [Section + ":Provider"] = "",
            [Section + ":Country"] = "",
            [Section + ":TextVersion"] = ""
        });

        provider.GetRequiredService<IStartupValidator>().Validate();

        var options = provider.GetRequiredService<IOptions<InternationalTransferOptions>>().Value;
        Assert.False(options.Enabled);
        Assert.Equal(string.Empty, options.Provider);
    }

    [Fact]
    public void MalformedEnabledMessage_TellsHowToFixIt()
    {
        var message = InternationalTransferOptionsRegistration.InvalidEnabledMessage;

        Assert.Contains("must be 'true' or 'false'", message);
        Assert.Contains("not the same as absent", message);
        Assert.Contains("stops startup", message);
    }
}
