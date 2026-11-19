using ArggonStores.Api.Options;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Infrastructure.Billing.Receptor.Arca;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Billing.Receptor;

/// <summary>
/// #1266: the <c>Billing:Receptor:Arca</c> switch is inert by default; the live adapter registers
/// only when enabled <b>and</b> configured, and the seed source (fail-closed) stays otherwise.
/// Also covers the strict options validator. No host/network is started.
/// </summary>
public class ArcaReceptorRegistrationTests
{
    private static ServiceProvider NewProvider(params (string Key, string? Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddReceptorConditionSource(configuration);
        return services.BuildServiceProvider();
    }

    private static string[] ConfiguredArca(string enabled = "true", string? certificate = null) =>
    [
        $"{ArcaReceptorOptions.SectionName}:Enabled", enabled,
        $"{ArcaReceptorOptions.SectionName}:Environment", "Homologacion",
        $"{ArcaReceptorOptions.SectionName}:Cuit", ArcaTestCertificate.Cuit,
        $"{ArcaReceptorOptions.SectionName}:CertificatePkcs12Base64", certificate ?? ArcaTestCertificate.Pkcs12Base64,
        $"{ArcaReceptorOptions.SectionName}:CertificatePassword", ArcaTestCertificate.Password,
    ];

    private static ServiceProvider NewProviderFromPairs(params string[] settingPairs) =>
        NewProvider(settingPairs.Chunk(2).Select(pair => (pair[0], (string?)pair[1])).ToArray());

    [Fact]
    public void DefaultConfiguration_RegistersConfigSeedSource()
    {
        using var provider = NewProvider();

        Assert.IsType<ConfigSeedReceptorConditionSource>(
            provider.GetRequiredService<IReceptorConditionSource>());
    }

    [Fact]
    public void EnabledButUnconfigured_KeepsConfigSeedSource_AndIsReported()
    {
        using var provider = NewProvider(
            ($"{ArcaReceptorOptions.SectionName}:Enabled", "true"));

        Assert.IsType<ConfigSeedReceptorConditionSource>(
            provider.GetRequiredService<IReceptorConditionSource>());

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new($"{ArcaReceptorOptions.SectionName}:Enabled", "true")])
            .Build();
        Assert.True(ArcaReceptorRegistration.IsEnabledButUnconfigured(configuration));
    }

    [Fact]
    public void EnabledAndConfigured_RegistersLiveArcaSource()
    {
        using var provider = NewProviderFromPairs(ConfiguredArca());

        Assert.IsType<ArcaReceptorConditionSource>(
            provider.GetRequiredService<IReceptorConditionSource>());
    }

    [Fact]
    public void DisabledWithWiring_StillRegistersConfigSeedSource()
    {
        using var provider = NewProviderFromPairs(ConfiguredArca(enabled: "false"));

        Assert.IsType<ConfigSeedReceptorConditionSource>(
            provider.GetRequiredService<IReceptorConditionSource>());
    }

    [Fact]
    public void DefaultConfiguration_IsNotReportedAsMisconfigured()
    {
        var configuration = new ConfigurationBuilder().Build();
        Assert.False(ArcaReceptorRegistration.IsEnabledButUnconfigured(configuration));
    }

    [Fact]
    public void OptionsBind_UnderBillingReceptorArca_WithoutEnablingAnything()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([
                new("Billing:Receptor:Arca:Enabled", "false"),
                new("Billing:Receptor:Arca:Environment", "Production"),
            ])
            .Build();

        var arca = configuration.GetSection(ArcaReceptorOptions.SectionName).Get<ArcaReceptorOptions>()!;
        Assert.False(arca.Enabled);
        Assert.False(arca.IsConfigured);
        Assert.Equal(ArcaReceptorOptions.ProductionFeParamEndpoint, arca.EffectiveFeParamEndpoint);

        // The parent Billing:Receptor section still binds to the seed options (Arca ignored).
        var receptor = configuration.GetSection(BillingReceptorOptions.SectionName).Get<BillingReceptorOptions>()!;
        Assert.Empty(receptor.ConditionSeed);
    }

    [Fact]
    public void DefaultOptions_AreInert_AndHomologacionFirst()
    {
        var options = new ArcaReceptorOptions();

        Assert.False(options.Enabled);
        Assert.False(options.IsConfigured);
        Assert.Equal(ArcaReceptorOptions.Homologacion, options.Environment);
        Assert.Equal("wsfe", options.ServiceName);
        Assert.Equal(ArcaReceptorOptions.HomologacionLoginEndpoint, options.EffectiveLoginEndpoint);
        Assert.Equal(ArcaReceptorOptions.HomologacionFeParamEndpoint, options.EffectiveFeParamEndpoint);
        Assert.Empty(options.ConditionMap);
        Assert.True(options.CacheTtlSeconds > 0);
        Assert.True(options.StaleRetentionSeconds >= 0);
    }

    [Fact]
    public void Validator_AcceptsDefaults_AndConfiguredHomologacion()
    {
        var validator = new ArcaReceptorOptionsValidator();

        Assert.True(validator.Validate(null, new ArcaReceptorOptions()).Succeeded);
        Assert.True(validator.Validate(null, ArcaTestOptions.Valid()).Succeeded);
    }

    [Theory]
    [InlineData(nameof(ArcaReceptorOptions.Environment), "Producton")]
    [InlineData(nameof(ArcaReceptorOptions.Environment), "")]
    [InlineData(nameof(ArcaReceptorOptions.Cuit), "123")]
    [InlineData(nameof(ArcaReceptorOptions.ServiceName), "WSFE")]
    [InlineData(nameof(ArcaReceptorOptions.TicketSigningDigest), "MD5")]
    [InlineData(nameof(ArcaReceptorOptions.HttpTimeoutSeconds), "0")]
    [InlineData(nameof(ArcaReceptorOptions.CacheTtlSeconds), "0")]
    [InlineData(nameof(ArcaReceptorOptions.StaleRetentionSeconds), "-1")]
    [InlineData(nameof(ArcaReceptorOptions.TicketMaxLifetimeMinutes), "721")]
    [InlineData(nameof(ArcaReceptorOptions.TicketRefreshMarginMinutes), "121")]
    [InlineData(nameof(ArcaReceptorOptions.FailureBackoffSeconds), "601")]
    public void Validator_RejectsMalformedValues(string property, string value)
    {
        var options = ArcaTestOptions.Valid();
        typeof(ArcaReceptorOptions).GetProperty(property)!.SetValue(
            options,
            property switch
            {
                nameof(ArcaReceptorOptions.Environment) => value,
                nameof(ArcaReceptorOptions.Cuit) => value,
                nameof(ArcaReceptorOptions.ServiceName) => value,
                nameof(ArcaReceptorOptions.TicketSigningDigest) => value,
                _ => int.Parse(value, System.Globalization.CultureInfo.InvariantCulture),
            });

        var result = new ArcaReceptorOptionsValidator().Validate(null, options);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public void Validator_RejectsNonHttpsEndpoint()
    {
        var options = ArcaTestOptions.Valid(o => o.FeParamEndpoint = "http://insecure.example/ws");

        var result = new ArcaReceptorOptionsValidator().Validate(null, options);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, failure => failure.Contains("https", StringComparison.Ordinal));
    }

    [Fact]
    public void Validator_RejectsInvalidBase64Certificate()
    {
        var options = ArcaTestOptions.Valid(o => o.CertificatePkcs12Base64 = "not-base64!");

        Assert.False(new ArcaReceptorOptionsValidator().Validate(null, options).Succeeded);
    }

    [Fact]
    public void Validator_RejectsUnknownOrDuplicatedConditionMap()
    {
        var unknownKey = ArcaTestOptions.Valid(o => o.ConditionMap =
        [
            new ArcaConditionMapEntry { ArcaId = 1, Key = "NoResponsable" },
        ]);
        Assert.False(new ArcaReceptorOptionsValidator().Validate(null, unknownKey).Succeeded);

        var duplicate = ArcaTestOptions.Valid(o => o.ConditionMap =
        [
            new ArcaConditionMapEntry { ArcaId = 1, Key = ReceptorDocRules.ResponsableInscripto },
            new ArcaConditionMapEntry { ArcaId = 1, Key = ReceptorDocRules.Exento },
        ]);
        Assert.False(new ArcaReceptorOptionsValidator().Validate(null, duplicate).Succeeded);

        var nonPositive = ArcaTestOptions.Valid(o => o.ConditionMap =
        [
            new ArcaConditionMapEntry { ArcaId = 0, Key = ReceptorDocRules.Exento },
        ]);
        Assert.False(new ArcaReceptorOptionsValidator().Validate(null, nonPositive).Succeeded);
    }

    [Fact]
    public void DefaultMapping_IsTheOfficialFourArcaIds()
    {
        // Q1 mapping — official ARCA IDs 1/4/5/6, revisited with the contador.
        Assert.Equal(
            [(1, ReceptorDocRules.ResponsableInscripto), (4, ReceptorDocRules.Exento),
             (5, ReceptorDocRules.ConsumidorFinal), (6, ReceptorDocRules.Monotributo)],
            ArcaConditionMapping.DefaultRules.Select(rule => (rule.ArcaId, rule.Key)).ToArray());
    }
}
