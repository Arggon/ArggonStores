using ArggonStores.Api.Options;
using ArggonStores.Domain.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.ApiOptions;

public class PosSettingsValidatorTests
{
    private readonly PosSettingsValidator _validator = CreateValidator(Environments.Production);

    private static PosSettingsValidator CreateValidator(string environmentName) =>
        new(new FakeHostEnvironment(environmentName));

    private static PosSettings SettingsWithFallback(bool enabled) =>
        new()
        {
#pragma warning disable CS0618 // Type or member is obsolete (rollback fallback, design D6)
            MercadoPago = new PosSettings.MercadoPagoSettings { FallbackEnabled = enabled }
#pragma warning restore CS0618
        };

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

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Validate_ProductionLike_FallbackEnabledTrue_Fails(string environmentName)
    {
        var validator = CreateValidator(environmentName);

        var result = validator.Validate(Options.DefaultName, SettingsWithFallback(enabled: true));

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, f => f.Contains("FallbackEnabled", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Validate_ProductionLike_FallbackEnabledFalse_Passes(string environmentName)
    {
        var validator = CreateValidator(environmentName);

        var result = validator.Validate(Options.DefaultName, SettingsWithFallback(enabled: false));

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void Validate_DevOrTesting_FallbackEnabledTrue_Passes(string environmentName)
    {
        var validator = CreateValidator(environmentName);

        var result = validator.Validate(Options.DefaultName, SettingsWithFallback(enabled: true));

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task Host_Start_Production_FallbackEnabledTrue_ThrowsOptionsValidationException()
    {
        using var host = CreateValidationHost(Environments.Production, fallbackEnabled: true);

        var ex = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());

        Assert.Contains("FallbackEnabled", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Host_Start_Staging_FallbackEnabledTrue_ThrowsOptionsValidationException()
    {
        using var host = CreateValidationHost("Staging", fallbackEnabled: true);

        var ex = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());

        Assert.Contains("FallbackEnabled", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Host_Start_Testing_FallbackEnabledTrue_Starts()
    {
        using var host = CreateValidationHost("Testing", fallbackEnabled: true);

        await host.StartAsync();
        await host.StopAsync();
    }

    private static IHost CreateValidationHost(string environmentName, bool fallbackEnabled)
    {
        return new HostBuilder()
            .UseEnvironment(environmentName)
            .ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["PosSettings:CurrencySymbol"] = "$",
                    ["PosSettings:CurrencyCode"] = "ARS",
                    ["PosSettings:MercadoPago:FallbackEnabled"] = fallbackEnabled ? "true" : "false",
                });
            })
            .ConfigureServices((ctx, services) =>
            {
                services.Configure<PosSettings>(ctx.Configuration.GetSection("PosSettings"));
                services.AddPosSettingsValidation();
            })
            .Build();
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
