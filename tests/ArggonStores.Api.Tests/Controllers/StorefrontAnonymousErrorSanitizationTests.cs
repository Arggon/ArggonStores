using System.Net;
using System.Net.Http.Json;
using System.Text;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Security regression tests (task-issue-40 / issue #40): anonymous storefront
/// endpoints must never echo internal exception messages (DomainValidationException,
/// InvalidOperationException wrapping MercadoPago gateway errors) in 4xx bodies.
/// The full detail stays server-side (logged); clients only get generic messages.
/// Deliberate contract messages (e.g. "Valid X-Order-Token header is required.")
/// are unaffected.
/// </summary>
public class StorefrontAnonymousErrorSanitizationTests : IClassFixture<PostgreSqlDatabaseFixture<StorefrontAnonymousErrorSanitizationTests>>
{
    private readonly PostgreSqlDatabaseFixture<StorefrontAnonymousErrorSanitizationTests> _fixture;

    private static readonly Guid StoreId = Guid.Parse("AAAA4001-0000-4000-8000-000000000001");
    private static readonly Guid PaidOrderId = Guid.Parse("CCCC4002-0000-4000-8000-000000000002");
    private static readonly Guid GatewayFailOrderId = Guid.Parse("CCCC4003-0000-4000-8000-000000000003");
    private static readonly Guid EmptyCartId = Guid.Parse("DDDD4004-0000-4000-8000-000000000004");

    private const string Subdomain = "error-sanitization";
    private const string InternalGatewayDetail = "INTERNAL-MP-DETAIL-do-not-leak";

    public StorefrontAnonymousErrorSanitizationTests(PostgreSqlDatabaseFixture<StorefrontAnonymousErrorSanitizationTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task PaymentPreference_WhenOrderAlreadyPaid_ReturnsGenericMessageWithoutInternalDetail()
    {
        using var factory = await CreateFactoryAsync(gatewayContent: SuccessfulPreferenceResponse);
        using var client = factory.CreateClient();

        var response = await SendPaymentPreferenceAsync(client, PaidOrderId, "order-token-paid");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("The payment preference could not be created. Please try again later.", body);
    }

    [Fact]
    public async Task PaymentPreference_WhenMercadoPagoGatewayFails_DoesNotLeakGatewayError()
    {
        using var factory = await CreateFactoryAsync(
            gatewayContent: $$"""{"error": "{{InternalGatewayDetail}}", "status": 500}""");
        using var client = factory.CreateClient();

        var response = await SendPaymentPreferenceAsync(client, GatewayFailOrderId, "order-token-gateway");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("The payment preference could not be created. Please try again later.", body);
        Assert.DoesNotContain(InternalGatewayDetail, body);
        Assert.DoesNotContain("MercadoPago", body);
    }

    [Fact]
    public async Task CreateOrder_WhenCartIsEmpty_ReturnsGenericMessageWithoutInternalDetail()
    {
        using var factory = await CreateFactoryAsync(gatewayContent: SuccessfulPreferenceResponse);
        using var client = factory.CreateClient();

        var request = new CreateOrderRequest
        {
            CartId = EmptyCartId,
            CustomerName = "Sanitization Customer",
            CustomerEmail = "sanitization@test.com",
            FulfillmentMethod = "Delivery"
        };

        var response = await client.PostAsJsonAsync($"/api/storefront/orders?subdomain={Subdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("The order could not be created. Please review your cart and try again.", body);
        Assert.DoesNotContain("Cart is empty", body);
    }

    [Fact]
    public async Task PaymentPreference_WhenTokenMissing_KeepsExplicitContractMessage()
    {
        using var factory = await CreateFactoryAsync(gatewayContent: SuccessfulPreferenceResponse);
        using var client = factory.CreateClient();

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders/{PaidOrderId}/payment-preference");
        request.Content = new StringContent(string.Empty, Encoding.UTF8, "application/json");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Valid X-Order-Token header is required.", await response.Content.ReadAsStringAsync());
    }

    private const string SuccessfulPreferenceResponse = """
        {
          "id": "pref-sanitization-1",
          "init_point": "https://www.mercadopago.com.ar/checkout/v1/redirect?pref=pref-sanitization-1",
          "sandbox_init_point": "https://sandbox.mercadopago.com.ar/checkout/v1/redirect?pref=pref-sanitization-1"
        }
        """;

    private async Task<HttpResponseMessage> SendPaymentPreferenceAsync(HttpClient client, Guid orderId, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders/{orderId}/payment-preference");
        request.Headers.Add("X-Order-Token", token);
        request.Content = new StringContent(string.Empty, Encoding.UTF8, "application/json");
        return await client.SendAsync(request);
    }

    private async Task<WebApplicationFactory<Program>> CreateFactoryAsync(string gatewayContent)
    {
        await _fixture.ResetDatabaseAsync();
        await using (var context = _fixture.CreateContext())
        {
            await SeedTestDataAsync(context);
        }

        var factory = new SanitizationTestFactory(gatewayContent, _fixture.ConnectionString);
        return factory;
    }

    private async Task SeedTestDataAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var store = new Store(StoreId, "Sanitization Store", "1 Sanitization Ave", null, null, null, null, null, null, Subdomain, now);
        await context.Stores.AddAsync(store);

        await context.EcommerceOrders.AddRangeAsync(
            CreateOrder(PaidOrderId, "order-token-paid", now, paymentStatus: PaymentStatus.Paid),
            CreateOrder(GatewayFailOrderId, "order-token-gateway", now, paymentStatus: PaymentStatus.Pending));

        await context.EcommerceCarts.AddAsync(new EcommerceCart(EmptyCartId, StoreId, now));

        await context.SaveChangesAsync();
    }

    private static EcommerceOrder CreateOrder(
        Guid id, string token, DateTime now, PaymentStatus paymentStatus) => new(
            id,
            StoreId,
            Guid.NewGuid(),
            token,
            "Sanitization Customer",
            "sanitization@test.com",
            null,
            FulfillmentMethod.Delivery,
            "1 Main St",
            null,
            "Springfield",
            null,
            null,
            null,
            100m,
            10m,
            110m,
            now)
        {
            PaymentTransactions =
        [
            new PaymentTransaction(Guid.NewGuid(), StoreId, id, "MercadoPago", 110m, paymentStatus, now)
        ]
        };

    private sealed class StubPreferenceHttpClient(string content) : MercadoPago.Http.IHttpClient
    {
        public Task<MercadoPago.Http.MercadoPagoResponse> SendAsync(
            MercadoPago.Http.MercadoPagoRequest request,
            MercadoPago.Http.IRetryStrategy retryStrategy,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new MercadoPago.Http.MercadoPagoResponse(500, new Dictionary<string, string>(), content));
        }
    }

    private sealed class SanitizationTestFactory(string gatewayContent, string connectionString)
        : IntegrationTestFactory(connectionString)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureServices(services =>
            {
                services.AddSingleton(_ => new MercadoPago.Client.Preference.PreferenceClient(
                    new StubPreferenceHttpClient(gatewayContent)));
            });
        }
    }
}
