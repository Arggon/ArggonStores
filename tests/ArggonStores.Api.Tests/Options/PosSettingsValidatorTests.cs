using ArggonStores.Api.Options;
using ArggonStores.Domain.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.ApiOptions;

public class PosSettingsValidatorTests
{
    private readonly PosSettingsValidator _validator = CreateValidator(Environments.Production);

    private static PosSettingsValidator CreateValidator(string environmentName) =>
        new(new FakeHostEnvironment(environmentName));

    [Fact]
    public void Validate_Defaults_AreValid()
    {
        var result = _validator.Validate(Options.DefaultName, new PosSettings());

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EmptyCurrencySymbol_Fails(string symbol)
    {
        var settings = new PosSettings { CurrencySymbol = symbol };

        var result = _validator.Validate(Options.DefaultName, settings);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f => f.Contains(nameof(PosSettings.CurrencySymbol)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EmptyCurrencyCode_Fails(string code)
    {
        var settings = new PosSettings { CurrencyCode = code };

        var result = _validator.Validate(Options.DefaultName, settings);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f => f.Contains(nameof(PosSettings.CurrencyCode)));
    }

    [Fact]
    public void Validate_oversizedCurrencySymbol_Fails()
    {
        var settings = new PosSettings { CurrencySymbol = new string('$', PosSettingsValidator.MaxCurrencySymbolLength + 1) };

        var result = _validator.Validate(Options.DefaultName, settings);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f => f.Contains(nameof(PosSettings.CurrencySymbol)) && f.Contains("characters"));
    }

    [Theory]
    [InlineData("US")]
    [InlineData("USDT")]
    [InlineData("us1")]
    public void Validate_NonIsoCurrencyCode_Fails(string code)
    {
        var settings = new PosSettings { CurrencyCode = code };

        var result = _validator.Validate(Options.DefaultName, settings);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f => f.Contains(nameof(PosSettings.CurrencyCode)));
    }

    [Fact]
    public void Validate_ControlCharacterInSymbol_Fails()
    {
        var settings = new PosSettings { CurrencySymbol = "$\u0001" };

        var result = _validator.Validate(Options.DefaultName, settings);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f => f.Contains("control characters"));
    }

    [Theory]
    [InlineData("$", "USD")]
    [InlineData(" $ ", "ars")]
    [InlineData("R$", "BRL")]
    public void Validate_SensibleValues_Pass(string symbol, string code)
    {
        var settings = new PosSettings { CurrencySymbol = symbol, CurrencyCode = code };

        var result = _validator.Validate(Options.DefaultName, settings);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_Production_FallbackEnabledTrue_Fails()
    {
        var validator = CreateValidator(Environments.Production);
        var settings = new PosSettings
        {
#pragma warning disable CS0618 // Type or member is obsolete (rollback fallback, design D6)
            MercadoPago = new PosSettings.MercadoPagoSettings { FallbackEnabled = true }
#pragma warning restore CS0618
        };

        var result = validator.Validate(Options.DefaultName, settings);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f =>
            f.Contains("FallbackEnabled", StringComparison.Ordinal)
            && f.Contains("Production", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_Production_FallbackEnabledFalse_Passes()
    {
        var validator = CreateValidator(Environments.Production);
        var settings = new PosSettings
        {
#pragma warning disable CS0618 // Type or member is obsolete (rollback fallback, design D6)
            MercadoPago = new PosSettings.MercadoPagoSettings { FallbackEnabled = false }
#pragma warning restore CS0618
        };

        var result = validator.Validate(Options.DefaultName, settings);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_Development_FallbackEnabledTrue_Passes()
    {
        var validator = CreateValidator(Environments.Development);
        var settings = new PosSettings
        {
#pragma warning disable CS0618 // Type or member is obsolete (rollback fallback, design D6)
            MercadoPago = new PosSettings.MercadoPagoSettings { FallbackEnabled = true }
#pragma warning restore CS0618
        };

        var result = validator.Validate(Options.DefaultName, settings);

        Assert.True(result.Succeeded);
    }

    private sealed class FakeHostEnvironment : IHostEnvironment
    {
        public FakeHostEnvironment(string environmentName)
        {
            EnvironmentName = environmentName;
        }

        public string EnvironmentName { get; set; }
        public string ApplicationName { get; set; } = "ArggonStores.Api.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
