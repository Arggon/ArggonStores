using ArggonStores.Shared.Store;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// bUnit tests for the Manager settings panel (spec store-settings — "Manager settings
/// panel"). The panel must render MercadoPago credential state as masked values or
/// configured/not-configured indicators — never plaintext secrets.
/// </summary>
public class StoreSettingsPageTest : BunitContext
{
    private static readonly Guid StoreId = Guid.Parse("AAAA0001-0000-4000-8000-000000000001");
    private const string PlaintextPublicKey = "APP_USR-PUBLIC_KEY_STORE_A_9876";

    private readonly Mock<IAuthState> _authState = new();
    private readonly Mock<IQueryCacheService> _cache = new();
    private readonly Mock<IApiClient> _apiClient = new();

    public StoreSettingsPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private StoreSettingsDto ConfiguredSettings() => new()
    {
        StoreId = StoreId,
        RequireIndependentApprover = true,
        MercadoPagoEnabled = true,
        MercadoPagoConfigured = true,
        MercadoPagoMode = "prod",
        MercadoPagoPublicKeyMasked = "••••9876",
        MercadoPagoOAuthConfigured = false
    };

    private void RegisterSettingsService(StoreSettingsDto dto)
    {
        _authState.SetupGet(a => a.StoreId).Returns(StoreId.ToString());
        _cache
            .Setup(c => c.GetOrFetchAsync(
                It.IsAny<string>(),
                It.IsAny<Func<Task<StoreSettingsDto>>>(),
                It.IsAny<QueryOptions>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StoreSettingsDto>(dto, isLoading: false, isError: false, error: null, isStale: false));

        Services.AddSingleton(_apiClient.Object);
        Services.AddSingleton(_cache.Object);
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(new StoreSettingsService(_apiClient.Object, _cache.Object, _authState.Object));
    }

    [Fact]
    public void ConfiguredStore_RendersMaskedCredentials_NotPlaintext()
    {
        RegisterSettingsService(ConfiguredSettings());

        var cut = Render<StoreSettings>();

        cut.WaitForAssertion(() => Assert.Contains("Configurado", cut.Markup));

        Assert.Contains("••••9876", cut.Markup);
        Assert.Contains("prod", cut.Markup);
        Assert.Contains("Ingreso manual", cut.Markup);
        Assert.DoesNotContain(PlaintextPublicKey, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void UnconfiguredStore_RendersNotConfiguredBadge_AndNoCredentialValues()
    {
        RegisterSettingsService(new StoreSettingsDto
        {
            StoreId = StoreId,
            RequireIndependentApprover = true,
            MercadoPagoEnabled = false,
            MercadoPagoConfigured = false,
            MercadoPagoPublicKeyMasked = string.Empty
        });

        var cut = Render<StoreSettings>();

        cut.WaitForAssertion(() => Assert.Contains("No configurado", cut.Markup));

        Assert.DoesNotContain("••••", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("APP_USR", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ReAuthorizationRequired_RendersReauthorizeBadge()
    {
        RegisterSettingsService(ConfiguredSettings() with
        {
            MercadoPagoOAuthConfigured = true,
            MercadoPagoOAuthNeedsReAuthorization = true
        });

        var cut = Render<StoreSettings>();

        cut.WaitForAssertion(() => Assert.Contains("Requiere re-autorización", cut.Markup));
        Assert.Contains("Reautorizar cuenta Mercado Pago", cut.Markup);
    }
}
