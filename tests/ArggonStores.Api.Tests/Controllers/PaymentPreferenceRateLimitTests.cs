using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Payment;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class PaymentPreferenceRateLimitTests : IClassFixture<PostgreSqlDatabaseFixture<PaymentPreferenceRateLimitTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<PaymentPreferenceRateLimitTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly Guid StoreId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly Guid CashierUserId = Guid.Parse("88888888-8888-8888-8888-888888888888");

    public PaymentPreferenceRateLimitTests(PostgreSqlDatabaseFixture<PaymentPreferenceRateLimitTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:PaymentPreference:PermitLimit"] = "2",
                        ["RateLimiting:PaymentPreference:WindowMinutes"] = "1"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    services.AddScoped<IMercadoPagoGateway>(_ => new FakeMercadoPagoGateway());
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(CashierUserId, "Cashier", StoreId));

        await _fixture.ResetDatabaseAsync();
        await SeedStoreCredentialsAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static PaymentPreferenceRequest ValidRequest(int index) => new()
    {
        Amount = 100m,
        ExternalReference = $"ext-{index}"
    };

    private async Task SeedStoreCredentialsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();
        var encryptedToken = await protector.EncryptAsync("TEST_ACCESS_TOKEN");

        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(StoreId, "Rate Limit Test Store", "999 Rate St", null, null, null, null, null, null, "rate-limit-test", now));

        var settings = new StoreSettings(Guid.NewGuid(), StoreId);
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: encryptedToken,
            publicKey: "TEST_PUBLIC_KEY",
            webhookSecretEncrypted: null,
            mode: "prod",
            collectorId: null,
            userId: null,
            refreshTokenEncrypted: null,
            authorizedAt: now);

        context.StoreSettings.Add(settings);
        await context.SaveChangesAsync();
    }

    private static string GenerateTestToken(Guid userId, string role, Guid storeId)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var issuer = "ArggonStores";
        var audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test{role.ToLower()}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLower()}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("StoreId", storeId.ToString())
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    [Fact]
    public async Task PaymentPreference_RateLimit_Returns429WithRetryAfter()
    {
        for (int i = 0; i < 3; i++)
        {
            var response = await _client.PostAsJsonAsync("/api/sales/payment-preference", ValidRequest(i));

            if (i < 2)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
            else
            {
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
                Assert.True(response.Headers.Contains("Retry-After"), "429 response must include Retry-After header");

                var retryAfterValue = response.Headers.GetValues("Retry-After").First();
                Assert.True(int.TryParse(retryAfterValue, out var retryAfterSeconds),
                    $"Retry-After must be a positive integer, got '{retryAfterValue}'");
                Assert.InRange(retryAfterSeconds, 1, 60);

                var body = await response.Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
                Assert.NotNull(body);
                Assert.True(body!.ContainsKey("retryAfter"), "429 response must include retryAfter field");
                Assert.True(body["retryAfter"].ValueKind == JsonValueKind.Number, "retryAfter must be a number");
            }
        }
    }

    private sealed class FakeMercadoPagoGateway : IMercadoPagoGateway
    {
        public string GetPublicKey() => "TEST_PUBLIC_KEY";

        public Task<MercadoPagoPreferenceResult> CreatePreferenceAsync(Guid storeId, MercadoPagoPreferenceRequest request, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new MercadoPagoPreferenceResult
            {
                InitPoint = "https://checkout.mercadopago.com.ar/test",
                PreferenceId = "test-preference-id"
            });
        }

        public Task<MercadoPagoCardPaymentResult> ProcessCardPaymentAsync(Guid storeId, MercadoPagoCardPaymentRequest request, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new MercadoPagoCardPaymentResult { Success = false, ErrorMessage = "Not implemented." });
        }
    }
}
