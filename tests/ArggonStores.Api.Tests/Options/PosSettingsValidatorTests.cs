using ArggonStores.Api.Options;
using ArggonStores.Domain.Configuration;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.ApiOptions;

public class PosSettingsValidatorTests
{
    private readonly PosSettingsValidator _validator = new();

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
}
