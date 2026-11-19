using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Payment;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class MercadoPagoGatewayFailureTests : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoGatewayFailureTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<MercadoPagoGatewayFailureTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly Guid StoreId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid CashierUserId = Guid.Parse("77777777-7777-7777-7777-777777777777");

    public MercadoPagoGatewayFailureTests(PostgreSqlDatabaseFixture<MercadoPagoGatewayFailureTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["PosSettings:MercadoPago:Enabled"] = "true",
                        ["PosSettings:MercadoPago:AccessToken"] = "TEST_ACCESS_TOKEN",
                        ["PosSettings:MercadoPago:PublicKey"] = "TEST_PUBLIC_KEY"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    services.AddScoped<IMercadoPagoGateway>(_ => new ThrowingMercadoPagoGateway());
                });
            }));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();
        await SeedStoreCredentialsAsync();

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = "cashier1",
            Password = "Test123!"
        });

        loginResponse.EnsureSuccessStatusCode();

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    [Fact]
    public async Task PaymentPreference_WhenGatewayFails_Returns400WithGatewayMessage()
    {
        var request = new PaymentPreferenceRequest
        {
            Amount = 100m,
            ExternalReference = "ext-ref-123"
        };

        var response = await _client.PostAsJsonAsync("/api/sales/payment-preference", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("MercadoPago access token is not configured.", await response.Content.ReadAsStringAsync());
    }

    private async Task SeedTestDataAsync()
    {
        var builder = new TestDataBuilder()
            .WithStore(StoreId, "Gateway Failure Test Store", "123 Gateway St", "gateway-test")
            .WithUser(CashierUserId, "cashier1", "Test123!", "Cashier One", UserRole.Cashier, StoreId);

        await builder.SaveAsync(_fixture.ConnectionString);
    }

    private async Task SeedStoreCredentialsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();
        var encryptedToken = await protector.EncryptAsync("TEST_ACCESS_TOKEN");

        await using var context = _fixture.CreateContext();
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
            authorizedAt: DateTime.UtcNow);

        context.StoreSettings.Add(settings);
        await context.SaveChangesAsync();
    }

    private sealed class ThrowingMercadoPagoGateway : IMercadoPagoGateway
    {
        public string GetPublicKey() => "TEST_PUBLIC_KEY";

        public Task<MercadoPagoPreferenceResult> CreatePreferenceAsync(Guid storeId, MercadoPagoPreferenceRequest request, CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("MercadoPago access token is not configured.");
        }


        public Task<MercadoPagoPreferenceResult?> GetPreferenceAsync(Guid storeId, string preferenceId, CancellationToken cancellationToken = default)
            => Task.FromResult<MercadoPagoPreferenceResult?>(null);

        public Task<MercadoPagoCardPaymentResult> ProcessCardPaymentAsync(Guid storeId, MercadoPagoCardPaymentRequest request, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new MercadoPagoCardPaymentResult { ErrorMessage = "Not implemented." });
        }
    }
}
