using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration tests for the per-store settings endpoints
/// <c>GET</c>/<c>PUT /api/stores/{id}/settings</c> (spec store-settings — "MercadoPago
/// credentials are managed through store settings", and store-mercadopago-credentials —
/// "Credentials are configurable only by a Manager"). Reads return masked credential
/// state, updates are Manager-only, a Manager cannot touch another store's settings
/// (403 via <c>RequireStore</c>), and stale concurrency is rejected.
/// </summary>
public class StoreSettingsEndpointsTests : IClassFixture<PostgreSqlDatabaseFixture<StoreSettingsEndpointsTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<StoreSettingsEndpointsTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;

    private static readonly Guid StoreA = Guid.Parse("AAAA0001-0000-4000-8000-000000000001");
    private static readonly Guid StoreB = Guid.Parse("BBBB0002-0000-4000-8000-000000000002");
    private static readonly Guid ManagerAId = Guid.Parse("CCCC0003-0000-4000-8000-000000000003");
    private static readonly Guid CashierAId = Guid.Parse("DDDD0004-0000-4000-8000-000000000004");
    private static readonly Guid ManagerBId = Guid.Parse("EEEE0005-0000-4000-8000-000000000005");

    private const string StoreAPublicKey = "APP_USR-PUBLIC_KEY_STORE_A_9876";
    private const string StoreAAccessToken = "APP_USR-ACCESS_TOKEN_STORE_A_123";
    private const string StoreAWebhookSecret = "store_a_webhook_secret";

    public StoreSettingsEndpointsTests(PostgreSqlDatabaseFixture<StoreSettingsEndpointsTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();

        var builder = new TestDataBuilder()
            .WithStore(StoreA, "Settings Store A", "123 Settings Ave", "settings-a")
            .WithStore(StoreB, "Settings Store B", "456 Settings Ave", "settings-b")
            .WithUser(ManagerAId, "managerA", "Test123!", "Manager A", UserRole.Manager, StoreA)
            .WithUser(CashierAId, "cashierA", "Test123!", "Cashier A", UserRole.Cashier, StoreA)
            .WithUser(ManagerBId, "managerB", "Test123!", "Manager B", UserRole.Manager, StoreB);

        await builder.SaveAsync(_fixture.ConnectionString);
    }

    public async Task DisposeAsync()
    {
    }

    [Fact]
    public async Task GetSettings_AsManagerOfStore_ReturnsMaskedCredentialState()
    {
        await ConfigureStoreACredentialsAsync();

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, ManagerAId, "Manager"));

        var response = await client.GetAsync($"/api/stores/{StoreA}/settings");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<StoreSettingsDto>();
        Assert.NotNull(dto);
        Assert.True(dto.MercadoPagoConfigured);
        Assert.True(dto.MercadoPagoEnabled);
        Assert.Equal("prod", dto.MercadoPagoMode);
        Assert.Equal("••••9876", dto.MercadoPagoPublicKeyMasked);
        Assert.DoesNotContain(StoreAAccessToken, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSettings_WhenNotConfigured_ReturnsConfiguredFalseAndNoMaskedValue()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, ManagerAId, "Manager"));

        var response = await client.GetAsync($"/api/stores/{StoreA}/settings");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<StoreSettingsDto>();
        Assert.NotNull(dto);
        Assert.False(dto.MercadoPagoConfigured);
        Assert.Equal(string.Empty, dto.MercadoPagoPublicKeyMasked);
    }

    [Fact]
    public async Task UpdateSettings_AsManager_EncryptsAndPersistsThenReadReturnsMasked()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, ManagerAId, "Manager"));

        var updateResponse = await client.PutAsJsonAsync($"/api/stores/{StoreA}/settings", new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = true,
            MercadoPagoAccessToken = StoreAAccessToken,
            MercadoPagoPublicKey = StoreAPublicKey,
            MercadoPagoWebhookSecret = StoreAWebhookSecret,
            MercadoPagoMode = "prod"
        });

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updated = await updateResponse.Content.ReadFromJsonAsync<StoreSettingsDto>();
        Assert.NotNull(updated);
        Assert.True(updated.MercadoPagoConfigured);
        Assert.Equal("••••9876", updated.MercadoPagoPublicKeyMasked);

        var readResponse = await client.GetAsync($"/api/stores/{StoreA}/settings");
        var read = await readResponse.Content.ReadFromJsonAsync<StoreSettingsDto>();
        Assert.NotNull(read);
        Assert.True(read.MercadoPagoConfigured);
        Assert.Equal("••••9876", read.MercadoPagoPublicKeyMasked);

        await using var verifyContext = _fixture.CreateContext();
        var stored = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(
            verifyContext.StoreSettings,
            s => s.StoreId == StoreA);
        Assert.NotEqual(StoreAAccessToken, stored.MercadoPagoAccessTokenEncrypted);
        Assert.NotEqual(StoreAWebhookSecret, stored.MercadoPagoWebhookSecretEncrypted);
    }

    [Fact]
    public async Task UpdateSettings_AsCashier_IsDenied()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, CashierAId, "Cashier"));

        var response = await client.PutAsJsonAsync($"/api/stores/{StoreA}/settings", new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = false
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        await using var verifyContext = _fixture.CreateContext();
        var settings = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleOrDefaultAsync(
            verifyContext.StoreSettings,
            s => s.StoreId == StoreA);
        Assert.Null(settings); // no settings row was created / modified by the denied write
    }

    [Fact]
    public async Task GetSettings_ManagerOfStoreA_RequestingStoreB_Returns403()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, ManagerAId, "Manager"));

        var response = await client.GetAsync($"/api/stores/{StoreB}/settings");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UpdateSettings_ManagerOfStoreA_RequestingStoreB_Returns403_AndDoesNotModifyStoreB()
    {
        await using (var seedContext = _fixture.CreateContext())
        {
            var settings = new ArggonStores.Domain.Entities.StoreSettings(Guid.NewGuid(), StoreB);
            seedContext.StoreSettings.Add(settings);
            await seedContext.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, ManagerAId, "Manager"));

        var response = await client.PutAsJsonAsync($"/api/stores/{StoreB}/settings", new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = false
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        await using var verifyContext = _fixture.CreateContext();
        var stored = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(
            verifyContext.StoreSettings,
            s => s.StoreId == StoreB);
        Assert.True(stored.RequireIndependentApprover);
    }

    private async Task ConfigureStoreACredentialsAsync()
    {
        await using var context = _fixture.CreateContext();
        using var scope = _factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<ArggonStores.Domain.Abstractions.IStoreCredentialProtector>();

        var settings = new ArggonStores.Domain.Entities.StoreSettings(Guid.NewGuid(), StoreA);
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: await protector.EncryptAsync(StoreAAccessToken),
            publicKey: StoreAPublicKey,
            webhookSecretEncrypted: await protector.EncryptAsync(StoreAWebhookSecret),
            mode: "prod",
            collectorId: "111222333",
            userId: "444555666",
            refreshTokenEncrypted: null,
            authorizedAt: DateTime.UtcNow);

        context.StoreSettings.Add(settings);
        await context.SaveChangesAsync();
    }

    // ── Delivery capability toggle (spec store-commerce-capabilities-140) ──

    [Fact]
    public async Task UpdateSettings_DisablingDelivery_PersistsAndReadsBack()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, ManagerAId, "Manager"));

        var updateResponse = await client.PutAsJsonAsync($"/api/stores/{StoreA}/settings", new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            DeliveryEnabled = false
        });

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updated = await updateResponse.Content.ReadFromJsonAsync<StoreSettingsDto>();
        Assert.NotNull(updated);
        Assert.False(updated.DeliveryEnabled);

        var readResponse = await client.GetAsync($"/api/stores/{StoreA}/settings");
        var read = await readResponse.Content.ReadFromJsonAsync<StoreSettingsDto>();
        Assert.NotNull(read);
        Assert.False(read.DeliveryEnabled);
    }

    [Fact]
    public async Task GetSettings_WithoutDeliveryToggleEverSet_ReportsDeliveryEnabled()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, ManagerAId, "Manager"));

        var response = await client.GetAsync($"/api/stores/{StoreA}/settings");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<StoreSettingsDto>();
        Assert.NotNull(dto);
        Assert.True(dto.DeliveryEnabled);
    }

    [Fact]
    public async Task UpdateSettings_WithoutDeliveryField_KeepsStoredDeliveryValue()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, ManagerAId, "Manager"));

        var disableResponse = await client.PutAsJsonAsync($"/api/stores/{StoreA}/settings", new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            DeliveryEnabled = false
        });
        Assert.Equal(HttpStatusCode.OK, disableResponse.StatusCode);

        // A later unrelated update (no delivery field) must not flip the toggle back on.
        var unrelatedResponse = await client.PutAsJsonAsync($"/api/stores/{StoreA}/settings", new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = false,
            Timezone = "America/Argentina/Buenos_Aires"
        });
        Assert.Equal(HttpStatusCode.OK, unrelatedResponse.StatusCode);

        var readResponse = await client.GetAsync($"/api/stores/{StoreA}/settings");
        var read = await readResponse.Content.ReadFromJsonAsync<StoreSettingsDto>();
        Assert.NotNull(read);
        Assert.False(read.DeliveryEnabled);
    }

    private static string GenerateTestToken(Guid storeId, Guid userId, string role)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("StoreId", storeId.ToString()),
            new("UserId", userId.ToString()),
            new("Username", $"user-{userId:N}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"user-{userId:N}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    [Fact]
    public async Task UpdateSettings_EnablingMercadoPagoWithoutLinkedAccount_Returns400WithSpecificCode()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, ManagerAId, "Manager"));

        var response = await client.PutAsJsonAsync($"/api/stores/{StoreA}/settings", new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = true
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(StoreSettingsErrorCodes.MercadoPagoNotLinked, doc.RootElement.GetProperty("code").GetString());
        Assert.Equal(StoreSettingsErrorCodes.MercadoPagoNotLinkedMessage, doc.RootElement.GetProperty("detail").GetString());
    }
}
