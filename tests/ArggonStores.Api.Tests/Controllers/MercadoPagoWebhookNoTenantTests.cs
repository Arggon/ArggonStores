using System.Net;
using System.Security.Cryptography;
using System.Text;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Architect #1038 must-fix: webhook ResolveStoreAsync must RunAs the resolved store
/// before StoreMercadoPagoResolver.ResolveAsync (StoreSettings is ITenantScoped).
/// Uses production <see cref="TenantContext"/> (starts unset) — not
/// <see cref="TestingDefaultPlatformTenantContext"/>, which hid the 500.
/// </summary>
public class MercadoPagoWebhookNoTenantTests
    : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoWebhookNoTenantTests>>, IAsyncLifetime
{
    private const string TestWebhookSecret = "test_webhook_secret_no_tenant";
    private const string TestAccessToken = "TEST_ACCESS_TOKEN_NO_TENANT";
    private const string TestUserId = "111222333";
    private const string TestCollectorId = "444555666";

    private static readonly Guid StoreId = Guid.Parse("c0c0c0c0-c0c0-c0c0-c0c0-c0c0c0c0c0c0");
    private static readonly Guid ProductId = Guid.Parse("d0d0d0d0-d0d0-d0d0-d0d0-d0d0d0d0d0d0");
    private static readonly Guid CategoryId = Guid.Parse("e0e0e0e0-e0e0-e0e0-e0e0-e0e0e0e0e0e0");
    private static readonly Guid OrderId = Guid.Parse("f0f0f0f0-f0f0-f0f0-f0f0-f0f0f0f0f0f0");

    private readonly PostgreSqlDatabaseFixture<MercadoPagoWebhookNoTenantTests> _fixture;
    private readonly ProductionTenantWebhookFactory _factory;
    private HttpClient _client = null!;

    public MercadoPagoWebhookNoTenantTests(PostgreSqlDatabaseFixture<MercadoPagoWebhookNoTenantTests> fixture)
    {
        _fixture = fixture;
        _factory = new ProductionTenantWebhookFactory(fixture.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await SeedAsync(context);
        await SeedCredentialsAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public void Factory_RegistersProductionTenantContext_NotTestingDefault()
    {
        using var scope = _factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        Assert.IsType<TenantContext>(tenant);
        Assert.False(tenant.HasStore);
        Assert.False(tenant.IsPlatform);
    }

    [Fact]
    public async Task Webhook_ClientePath_WithProductionTenant_ReturnsOk()
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"90001\"}}";
        var (ts, signature) = ComputeSignature(body, dataId: "90001");

        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/webhooks/mercadopago?data.id=90001&cliente={StoreId}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        Assert.IsType<TenantContext>(tenant);
        using (tenant.RunAsPlatform("verify-webhook-event"))
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var evt = await context.WebhookEvents.SingleAsync();
            Assert.Equal(StoreId, evt.StoreId);
            Assert.Equal("90001", evt.ProviderReference);
        }
    }

    [Fact]
    public async Task Webhook_UserIdPath_WithProductionTenant_ReturnsOk()
    {
        var body =
            "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"90002\"},\"user_id\":\"111222333\"}";
        var (ts, signature) = ComputeSignature(body, dataId: "90002");

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/mercadopago?data.id=90002");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        using (tenant.RunAsPlatform("verify-webhook-event-user"))
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var evt = await context.WebhookEvents.SingleAsync();
            Assert.Equal(StoreId, evt.StoreId);
            Assert.Equal("90002", evt.ProviderReference);
        }
    }

    private (string ts, string signature) ComputeSignature(string rawBody, string dataId)
    {
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        const string requestId = "req-123";
        var manifest = $"id:{dataId.ToLowerInvariant()};request-id:{requestId};ts:{ts};";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(TestWebhookSecret));
        var signature = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(manifest)))
            .ToLowerInvariant();
        return (ts, signature);
    }

    private async Task SeedCredentialsAsync()
    {
        // Options-only context bypasses the tenant filter for seed writes.
        await using var context = _fixture.CreateContext();
        using var scope = _factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();

        var settings = new StoreSettings(Guid.NewGuid(), StoreId);
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: await protector.EncryptAsync(TestAccessToken),
            publicKey: "TEST_PUBLIC_KEY",
            webhookSecretEncrypted: await protector.EncryptAsync(TestWebhookSecret),
            mode: "sandbox",
            collectorId: TestCollectorId,
            userId: TestUserId,
            refreshTokenEncrypted: null);
        context.StoreSettings.Add(settings);
        await context.SaveChangesAsync();
    }

    private static async Task SeedAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;
        await context.Stores.AddAsync(
            new Store(StoreId, "No-Tenant Webhook Store", "1 Test", null, null, null, null, null, null, "no-tenant-wh", now));
        await context.Categories.AddAsync(new Category { Id = CategoryId, Name = "Cat" });
        await context.Products.AddAsync(
            new Product(ProductId, "NTWH001", "Product", null, UnitType.Unit, 0.10m, CategoryId, now, true));
        await context.StoreInventories.AddAsync(new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 10m, 1, now));
        await context.EcommerceOrders.AddAsync(new EcommerceOrder(
            OrderId, StoreId, Guid.Empty, null!, "Cust", "c@test.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null,
            10m, 1m, 11m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now));
        await context.SaveChangesAsync();
    }

    /// <summary>
    /// Keeps production <see cref="TenantContext"/> (fail-closed when unset) instead of
    /// the integration Testing default that starts as RunAsPlatform.
    /// </summary>
    private sealed class ProductionTenantWebhookFactory : IntegrationTestFactory
    {
        public ProductionTenantWebhookFactory(string connectionString)
            : base(connectionString)
        {
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                var regs = services.Where(d => d.ServiceType == typeof(ITenantContext)).ToList();
                foreach (var reg in regs)
                {
                    services.Remove(reg);
                }

                services.AddScoped<ITenantContext, TenantContext>();
            });
        }
    }
}
