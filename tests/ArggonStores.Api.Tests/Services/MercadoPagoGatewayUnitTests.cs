using System.Collections.Concurrent;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Infrastructure.Payments;
using MercadoPago.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Unit tests for <see cref="MercadoPagoGateway"/> and
/// <see cref="MercadoPagoPaymentReader"/> (spec store-mercadopago-credentials —
/// "Payments and preferences use per-request credentials"). Every SDK call must carry
/// the resolved store's access token via per-request <c>RequestOptions.AccessToken</c>
/// (surfaced by the SDK as the <c>Authorization: Bearer &lt;token&gt;</c> header), and the
/// global static <c>MercadoPagoConfig.AccessToken</c> must never be mutated, so concurrent
/// requests for different stores never race on shared global state.
/// </summary>
public class MercadoPagoGatewayUnitTests
{
    private static readonly Guid StoreA = Guid.Parse("aaaa0001-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid StoreB = Guid.Parse("bbbb0002-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private const string StoreAToken = "STORE_A_ACCESS_TOKEN";
    private const string StoreBToken = "STORE_B_ACCESS_TOKEN";

    private const string PreferenceResponse = """
        {
          "id": "pref-123",
          "init_point": "https://www.mercadopago.com.ar/checkout/v1/redirect?pref=pref-123",
          "sandbox_init_point": "https://sandbox.mercadopago.com.ar/checkout/v1/redirect?pref=pref-123"
        }
        """;

    private const string PaymentResponse = """
        {
          "id": 12345678,
          "status": "approved",
          "status_detail": "accredited",
          "external_reference": "order-ref-1"
        }
        """;

    private static Mock<IStoreMercadoPagoResolver> ResolverFor(string tokenA, string tokenB)
    {
        var resolver = new Mock<IStoreMercadoPagoResolver>();
        resolver
            .Setup(r => r.ResolveAsync(StoreA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreMercadoPagoCredentials
            {
                AccessToken = tokenA,
                PublicKey = "APP_USR-PUBLIC_KEY_A",
                WebhookSecret = "SECRET_A",
                Mode = "sandbox",
                SellerEmail = "seller-a@testuser.com"
            });
        resolver
            .Setup(r => r.ResolveAsync(StoreB, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreMercadoPagoCredentials
            {
                AccessToken = tokenB,
                PublicKey = "APP_USR-PUBLIC_KEY_B",
                WebhookSecret = "SECRET_B",
                Mode = "sandbox",
                SellerEmail = "seller-b@testuser.com"
            });
        return resolver;
    }

    private static MercadoPagoGateway CreateGateway(
        Mock<IStoreMercadoPagoResolver> resolver,
        CapturingHttpClient preferenceClient,
        CapturingHttpClient paymentClient,
        PosSettings? posSettings = null)
        => new(
            resolver.Object,
            Options.Create(posSettings ?? new PosSettings()),
            new MercadoPago.Client.Preference.PreferenceClient(preferenceClient),
            new MercadoPago.Client.Payment.PaymentClient(paymentClient),
            NullLogger<MercadoPagoGateway>.Instance);

    private static MercadoPagoPaymentReader CreateReader(
        Mock<IStoreMercadoPagoResolver> resolver,
        CapturingHttpClient paymentClient)
        => new(
            resolver.Object,
            new MercadoPago.Client.Payment.PaymentClient(paymentClient),
            NullLogger<MercadoPagoPaymentReader>.Instance);

    private static MercadoPagoPreferenceRequest NewPreferenceRequest() => new()
    {
        ExternalReference = "ext-ref-1",
        Items =
        [
            new MercadoPagoPreferenceItem { ExternalId = "sku-1", Title = "Whole Milk 1L", Description = "Ref: ext-ref-1", UnitPrice = 3.99m, Quantity = 1 }
        ]
    };

    private static MercadoPagoCardPaymentRequest NewCardPaymentRequest() => new()
    {
        Token = "tok_card",
        PaymentMethodId = "visa",
        Installments = 1,
        PayerEmail = "buyer@example.com",
        Amount = 99.90m,
        ExternalReference = "sale-ref-1"
    };

    private static MercadoPagoCardPaymentRequest NewCardPaymentRequestWithoutPayerEmail() => new()
    {
        Token = "tok_card",
        PaymentMethodId = "visa",
        Installments = 1,
        Amount = 99.90m,
        ExternalReference = "sale-ref-1"
    };

    // ── MercadoPagoGateway ────────────────────────────────────────────────────

    [Fact]
    public async Task CreatePreference_SendsStoreAccessTokenInRequestOptions()
    {
        var resolver = ResolverFor(StoreAToken, StoreBToken);
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(resolver, preferenceClient, new CapturingHttpClient("{}"));

        var result = await gateway.CreatePreferenceAsync(StoreA, NewPreferenceRequest());

        Assert.Equal("pref-123", result.PreferenceId);
        Assert.Equal(
            "https://sandbox.mercadopago.com.ar/checkout/v1/redirect?pref=pref-123",
            result.InitPoint);
        Assert.Equal("Bearer STORE_A_ACCESS_TOKEN", preferenceClient.AuthorizationHeader(0));
    }

    [Fact]
    public async Task CreatePreference_UnconfiguredStore_Throws()
    {
        var resolver = new Mock<IStoreMercadoPagoResolver>();
        resolver
            .Setup(r => r.ResolveAsync(StoreA, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreMercadoPagoCredentials?)null);
        var gateway = CreateGateway(resolver, new CapturingHttpClient(PreferenceResponse), new CapturingHttpClient("{}"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => gateway.CreatePreferenceAsync(StoreA, NewPreferenceRequest()));
    }

    [Fact]
    public async Task CreatePreference_AppendsStoreIdToNotificationUrl()
    {
        var resolver = ResolverFor(StoreAToken, StoreBToken);
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(resolver, preferenceClient, new CapturingHttpClient("{}"));

        await gateway.CreatePreferenceAsync(StoreA, NewPreferenceRequest());

        Assert.Contains($"?cliente={StoreA}", preferenceClient.RequestContent(0), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreatePreference_WithDefaultPosSettings_UsesArs()
    {
        var resolver = ResolverFor(StoreAToken, StoreBToken);
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(resolver, preferenceClient, new CapturingHttpClient("{}"));

        await gateway.CreatePreferenceAsync(StoreA, NewPreferenceRequest());

        Assert.Contains("\"currency_id\":\"ARS\"", preferenceClient.RequestContent(0), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreatePreference_ConfiguredCurrency_OverridesDefault()
    {
        var resolver = ResolverFor(StoreAToken, StoreBToken);
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(resolver, preferenceClient, new CapturingHttpClient("{}"),
            new PosSettings { CurrencyCode = "usd" });

        await gateway.CreatePreferenceAsync(StoreA, NewPreferenceRequest());

        Assert.Contains("\"currency_id\":\"USD\"", preferenceClient.RequestContent(0), StringComparison.Ordinal);
    }

    // ── #884 back_urls / auto_return ──────────────────────────────────────────

    private static readonly Guid OrderA = Guid.Parse("0a0a0a0a-0000-0000-0000-00000000000a");
    private static readonly Guid OrderB = Guid.Parse("0b0b0b0b-0000-0000-0000-00000000000b");

    private static MercadoPagoPreferenceRequest NewStorefrontPreferenceRequest(string subdomain, Guid orderId) => new()
    {
        ExternalReference = orderId.ToString(),
        Items = NewPreferenceRequest().Items,
        StorefrontReturn = new MercadoPagoStorefrontReturn(subdomain, orderId)
    };

    private static System.Text.Json.JsonElement Body(CapturingHttpClient client, int index)
        => System.Text.Json.JsonDocument.Parse(client.RequestContent(index)!).RootElement;

    [Fact]
    public async Task CreatePreference_HttpsStorefrontBase_SetsBackUrlsToStoreOrderPage_AndAutoReturnApproved()
    {
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(ResolverFor(StoreAToken, StoreBToken), preferenceClient, new CapturingHttpClient("{}"),
            new PosSettings { StorefrontBaseUrl = "https://shop.example.com/", ApiBaseUrl = "https://api.example.com" });

        await gateway.CreatePreferenceAsync(StoreA, NewStorefrontPreferenceRequest("tienda-a", OrderA));

        var body = Body(preferenceClient, 0);
        var expected = $"https://shop.example.com/marketplace/stores/tienda-a?orderId={OrderA}&paymentStatus=";
        var backUrls = body.GetProperty("back_urls");
        Assert.Equal(expected + "success", backUrls.GetProperty("success").GetString());
        Assert.Equal(expected + "pending", backUrls.GetProperty("pending").GetString());
        Assert.Equal(expected + "failure", backUrls.GetProperty("failure").GetString());
        Assert.Equal("approved", body.GetProperty("auto_return").GetString());
    }

    [Fact]
    public async Task CreatePreference_BackUrlsAreTenantCorrect_PerStoreAndOrder()
    {
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(ResolverFor(StoreAToken, StoreBToken), preferenceClient, new CapturingHttpClient("{}"),
            new PosSettings { StorefrontBaseUrl = "https://shop.example.com" });

        await gateway.CreatePreferenceAsync(StoreA, NewStorefrontPreferenceRequest("tienda-a", OrderA));
        await gateway.CreatePreferenceAsync(StoreB, NewStorefrontPreferenceRequest("tienda-b", OrderB));

        var successA = Body(preferenceClient, 0).GetProperty("back_urls").GetProperty("success").GetString();
        var successB = Body(preferenceClient, 1).GetProperty("back_urls").GetProperty("success").GetString();
        Assert.Equal($"https://shop.example.com/marketplace/stores/tienda-a?orderId={OrderA}&paymentStatus=success", successA);
        Assert.Equal($"https://shop.example.com/marketplace/stores/tienda-b?orderId={OrderB}&paymentStatus=success", successB);
    }

    [Fact]
    public async Task CreatePreference_BackUrlsComeFromConfigOnly_NotFromApiBaseUrlOrAnyHost()
    {
        // The gateway has no request/Host input: back_urls use StorefrontBaseUrl only,
        // never the API base URL (the old controller code built them from Request.Host).
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(ResolverFor(StoreAToken, StoreBToken), preferenceClient, new CapturingHttpClient("{}"),
            new PosSettings { StorefrontBaseUrl = "https://shop.example.com", ApiBaseUrl = "https://evil-host.example.net" });

        await gateway.CreatePreferenceAsync(StoreA, NewStorefrontPreferenceRequest("tienda-a", OrderA));

        var backUrls = Body(preferenceClient, 0).GetProperty("back_urls");
        foreach (var key in new[] { "success", "pending", "failure" })
        {
            var url = new Uri(backUrls.GetProperty(key).GetString()!);
            Assert.Equal("shop.example.com", url.Host);
        }
    }

    [Fact]
    public async Task CreatePreference_HttpStorefrontBase_SetsBackUrlsButNoAutoReturn()
    {
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(ResolverFor(StoreAToken, StoreBToken), preferenceClient, new CapturingHttpClient("{}"),
            new PosSettings { StorefrontBaseUrl = "http://localhost:5002" });

        await gateway.CreatePreferenceAsync(StoreA, NewStorefrontPreferenceRequest("tienda-a", OrderA));

        var body = Body(preferenceClient, 0);
        Assert.Equal(
            $"http://localhost:5002/marketplace/stores/tienda-a?orderId={OrderA}&paymentStatus=success",
            body.GetProperty("back_urls").GetProperty("success").GetString());
        Assert.False(body.TryGetProperty("auto_return", out var autoReturn) && autoReturn.ValueKind == System.Text.Json.JsonValueKind.String);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("ftp://shop.example.com")]
    public async Task CreatePreference_NoUsableStorefrontBase_SendsNoBackUrlsOrAutoReturn(string? storefrontBaseUrl)
    {
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(ResolverFor(StoreAToken, StoreBToken), preferenceClient, new CapturingHttpClient("{}"),
            new PosSettings { StorefrontBaseUrl = storefrontBaseUrl });

        await gateway.CreatePreferenceAsync(StoreA, NewStorefrontPreferenceRequest("tienda-a", OrderA));

        var body = Body(preferenceClient, 0);
        Assert.False(body.TryGetProperty("back_urls", out var b) && b.ValueKind == System.Text.Json.JsonValueKind.Object);
        Assert.False(body.TryGetProperty("auto_return", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.String);
    }

    [Fact]
    public async Task CreatePreference_WithoutStorefrontReturn_SendsNoBackUrls()
    {
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(ResolverFor(StoreAToken, StoreBToken), preferenceClient, new CapturingHttpClient("{}"),
            new PosSettings { StorefrontBaseUrl = "https://shop.example.com" });

        await gateway.CreatePreferenceAsync(StoreA, NewPreferenceRequest());

        var body = Body(preferenceClient, 0);
        Assert.False(body.TryGetProperty("back_urls", out var b) && b.ValueKind == System.Text.Json.JsonValueKind.Object);
        Assert.False(body.TryGetProperty("auto_return", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.String);
    }

    // ── #892 account "Pagar ahora" back_urls ──────────────────────────────────

    private static MercadoPagoPreferenceRequest NewAccountPreferenceRequest(Guid orderId) => new()
    {
        ExternalReference = orderId.ToString(),
        Items = NewPreferenceRequest().Items,
        AccountReturnOrderId = orderId
    };

    [Fact]
    public async Task CreatePreference_AccountPayNow_HttpsBase_SetsBackUrlsToAccountOrderPage_AndAutoReturnApproved()
    {
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(ResolverFor(StoreAToken, StoreBToken), preferenceClient, new CapturingHttpClient("{}"),
            new PosSettings { StorefrontBaseUrl = "https://shop.example.com/", ApiBaseUrl = "https://evil-host.example.net" });

        await gateway.CreatePreferenceAsync(StoreA, NewAccountPreferenceRequest(OrderA));

        var body = Body(preferenceClient, 0);
        var expected = $"https://shop.example.com/account/orders/{OrderA}?paymentStatus=";
        var backUrls = body.GetProperty("back_urls");
        Assert.Equal(expected + "success", backUrls.GetProperty("success").GetString());
        Assert.Equal(expected + "pending", backUrls.GetProperty("pending").GetString());
        Assert.Equal(expected + "failure", backUrls.GetProperty("failure").GetString());
        Assert.Equal("approved", body.GetProperty("auto_return").GetString());
    }

    [Fact]
    public async Task CreatePreference_AccountPayNow_TwoStores_EachOrderGetsItsOwnPage()
    {
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(ResolverFor(StoreAToken, StoreBToken), preferenceClient, new CapturingHttpClient("{}"),
            new PosSettings { StorefrontBaseUrl = "https://shop.example.com" });

        await gateway.CreatePreferenceAsync(StoreA, NewAccountPreferenceRequest(OrderA));
        await gateway.CreatePreferenceAsync(StoreB, NewAccountPreferenceRequest(OrderB));

        Assert.Equal($"https://shop.example.com/account/orders/{OrderA}?paymentStatus=success",
            Body(preferenceClient, 0).GetProperty("back_urls").GetProperty("success").GetString());
        Assert.Equal($"https://shop.example.com/account/orders/{OrderB}?paymentStatus=success",
            Body(preferenceClient, 1).GetProperty("back_urls").GetProperty("success").GetString());
        Assert.Equal("Bearer STORE_B_ACCESS_TOKEN", preferenceClient.AuthorizationHeader(1));
    }

    [Fact]
    public async Task CreatePreference_AccountPayNow_HttpBase_SetsBackUrlsButNoAutoReturn()
    {
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(ResolverFor(StoreAToken, StoreBToken), preferenceClient, new CapturingHttpClient("{}"),
            new PosSettings { StorefrontBaseUrl = "http://localhost:5002" });

        await gateway.CreatePreferenceAsync(StoreA, NewAccountPreferenceRequest(OrderA));

        var body = Body(preferenceClient, 0);
        Assert.Equal($"http://localhost:5002/account/orders/{OrderA}?paymentStatus=success",
            body.GetProperty("back_urls").GetProperty("success").GetString());
        Assert.False(body.TryGetProperty("auto_return", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.String);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("ftp://shop.example.com")]
    public async Task CreatePreference_AccountPayNow_NoUsableBase_SendsNoBackUrlsOrAutoReturn(string? storefrontBaseUrl)
    {
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(ResolverFor(StoreAToken, StoreBToken), preferenceClient, new CapturingHttpClient("{}"),
            new PosSettings { StorefrontBaseUrl = storefrontBaseUrl });

        await gateway.CreatePreferenceAsync(StoreA, NewAccountPreferenceRequest(OrderA));

        var body = Body(preferenceClient, 0);
        Assert.False(body.TryGetProperty("back_urls", out var b) && b.ValueKind == System.Text.Json.JsonValueKind.Object);
        Assert.False(body.TryGetProperty("auto_return", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.String);
    }

    [Fact]
    public async Task ProcessCardPayment_SendsStoreAccessToken_AndNeverMutatesGlobalStatic()
    {
        var resolver = ResolverFor(StoreAToken, StoreBToken);
        var paymentClient = new CapturingHttpClient(PaymentResponse);
        var gateway = CreateGateway(resolver, new CapturingHttpClient("{}"), paymentClient);

        var previousGlobal = MercadoPago.Config.MercadoPagoConfig.AccessToken;
        MercadoPago.Config.MercadoPagoConfig.AccessToken = "GLOBAL_SENTINEL_TOKEN";
        try
        {
            var result = await gateway.ProcessCardPaymentAsync(StoreA, NewCardPaymentRequest());

            Assert.True(result.Success);
            Assert.Equal(12345678L, result.PaymentId);
            Assert.Equal("accredited", result.StatusDetail);
            Assert.Equal("Bearer STORE_A_ACCESS_TOKEN", paymentClient.AuthorizationHeader(0));
            Assert.Equal("GLOBAL_SENTINEL_TOKEN", MercadoPago.Config.MercadoPagoConfig.AccessToken);
        }
        finally
        {
            MercadoPago.Config.MercadoPagoConfig.AccessToken = previousGlobal;
        }
    }

    [Fact]
    public async Task ProcessCardPayment_UnconfiguredStore_ReturnsErrorMessage()
    {
        var resolver = new Mock<IStoreMercadoPagoResolver>();
        resolver
            .Setup(r => r.ResolveAsync(StoreA, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreMercadoPagoCredentials?)null);
        var paymentClient = new CapturingHttpClient(PaymentResponse);
        var gateway = CreateGateway(resolver, new CapturingHttpClient("{}"), paymentClient);

        var result = await gateway.ProcessCardPaymentAsync(StoreA, NewCardPaymentRequest());

        Assert.False(result.Success);
        Assert.Contains("not configured", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, paymentClient.RequestCount);
    }

    [Fact]
    public async Task ProcessCardPayment_MissingPayerEmail_UsesResolverSellerEmail()
    {
        var resolver = ResolverFor(StoreAToken, StoreBToken);
        var paymentClient = new CapturingHttpClient(PaymentResponse);
        var gateway = CreateGateway(resolver, new CapturingHttpClient("{}"), paymentClient);

        var request = NewCardPaymentRequestWithoutPayerEmail();

        var result = await gateway.ProcessCardPaymentAsync(StoreA, request);

        Assert.True(result.Success);
        Assert.Contains("\"seller-a@testuser.com\"", paymentClient.RequestContent(0), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProcessCardPayment_SandboxMode_AlwaysUsesTestPayerEmail()
    {
        var resolver = ResolverFor(StoreAToken, StoreBToken);
        var paymentClient = new CapturingHttpClient(PaymentResponse);
        var gateway = CreateGateway(resolver, new CapturingHttpClient("{}"), paymentClient);

        var result = await gateway.ProcessCardPaymentAsync(StoreA, NewCardPaymentRequest());

        Assert.True(result.Success);
        Assert.Contains("\"seller-a@testuser.com\"", paymentClient.RequestContent(0), StringComparison.Ordinal);
        Assert.DoesNotContain("buyer@example.com", paymentClient.RequestContent(0), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConcurrentPaymentsForDifferentStores_CarryDistinctTokens()
    {
        var resolver = ResolverFor(StoreAToken, StoreBToken);
        var paymentClient = new CapturingHttpClient(PaymentResponse);
        var gateway = CreateGateway(resolver, new CapturingHttpClient("{}"), paymentClient);

        await Task.WhenAll(
            Task.Run(() => gateway.ProcessCardPaymentAsync(StoreA, NewCardPaymentRequest())),
            Task.Run(() => gateway.ProcessCardPaymentAsync(StoreB, NewCardPaymentRequest())));

        Assert.Equal(2, paymentClient.RequestCount);
        var tokens = paymentClient.AuthorizationHeaders().OrderBy(h => h).ToArray();
        Assert.Equal(new[] { "Bearer STORE_A_ACCESS_TOKEN", "Bearer STORE_B_ACCESS_TOKEN" }, tokens);
    }

    // ── MercadoPagoPaymentReader ──────────────────────────────────────────────

    [Fact]
    public async Task GetPayment_SendsStoreAccessTokenAndReturnsPaymentDetails()
    {
        var resolver = ResolverFor(StoreAToken, StoreBToken);
        var paymentClient = new CapturingHttpClient(PaymentResponse);
        var reader = CreateReader(resolver, paymentClient);

        var details = await reader.GetPaymentAsync(StoreA, "12345678");

        Assert.NotNull(details);
        Assert.Equal("approved", details.Status);
        Assert.Equal("order-ref-1", details.ExternalReference);
        Assert.Equal("Bearer STORE_A_ACCESS_TOKEN", paymentClient.AuthorizationHeader(0));
    }

    [Fact]
    public async Task GetPayment_NonNumericPaymentId_ReturnsNullWithoutCallingSdk()
    {
        var resolver = ResolverFor(StoreAToken, StoreBToken);
        var paymentClient = new CapturingHttpClient(PaymentResponse);
        var reader = CreateReader(resolver, paymentClient);

        var details = await reader.GetPaymentAsync(StoreA, "not-a-number");

        Assert.Null(details);
        Assert.Equal(0, paymentClient.RequestCount);
    }

    [Fact]
    public async Task GetPayment_UnconfiguredStore_ReturnsNullWithoutCallingSdk()
    {
        var resolver = new Mock<IStoreMercadoPagoResolver>();
        resolver
            .Setup(r => r.ResolveAsync(StoreA, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreMercadoPagoCredentials?)null);
        var paymentClient = new CapturingHttpClient(PaymentResponse);
        var reader = CreateReader(resolver, paymentClient);

        var details = await reader.GetPaymentAsync(StoreA, "12345678");

        Assert.Null(details);
        Assert.Equal(0, paymentClient.RequestCount);
    }

    // ── Capturing HTTP client ─────────────────────────────────────────────────

    private sealed class CapturingHttpClient(string responseContent) : MercadoPago.Http.IHttpClient
    {
        private readonly ConcurrentQueue<MercadoPagoRequest> _requests = new();

        public int RequestCount => _requests.Count;

        public Task<MercadoPago.Http.MercadoPagoResponse> SendAsync(
            MercadoPago.Http.MercadoPagoRequest request,
            MercadoPago.Http.IRetryStrategy retryStrategy,
            CancellationToken cancellationToken)
        {
            _requests.Enqueue(request);
            return Task.FromResult(new MercadoPago.Http.MercadoPagoResponse(201, new Dictionary<string, string>(), responseContent));
        }

        public string? AuthorizationHeader(int index) => HeadersOf(index).TryGetValue("Authorization", out var value) ? value : null;

        public IEnumerable<string> AuthorizationHeaders() => _requests
            .Select(r => r.Headers.TryGetValue("Authorization", out var value) ? value : string.Empty);

        public string? RequestContent(int index) => _requests.ElementAt(index).Content;

        private IDictionary<string, string> HeadersOf(int index) => _requests.ElementAt(index).Headers;
    }

    // Security P2 on #907: order preferences expire at MP (expires + expiration_date_to,
    // ISO-8601 with an explicit offset); requests without ExpiresAt send neither field.
    [Fact]
    public async Task CreatePreference_WithExpiresAt_SendsExpiresAndIsoExpirationDateTo()
    {
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(ResolverFor(StoreAToken, StoreBToken), preferenceClient, new CapturingHttpClient("{}"));
        var request = new MercadoPagoPreferenceRequest
        {
            ExternalReference = OrderA.ToString(),
            Items = NewPreferenceRequest().Items,
            AccountReturnOrderId = OrderA,
            ExpiresAt = new DateTimeOffset(2026, 10, 24, 16, 30, 0, TimeSpan.FromHours(-3))
        };

        await gateway.CreatePreferenceAsync(StoreA, request);

        var body = Body(preferenceClient, 0);
        Assert.True(body.GetProperty("expires").GetBoolean());
        var raw = body.GetProperty("expiration_date_to").GetString();
        Assert.Equal("2026-10-24T19:30:00.000Z", raw);
        Assert.Equal(request.ExpiresAt, DateTimeOffset.Parse(raw!, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task CreatePreference_WithoutExpiresAt_SendsNoExpiration()
    {
        var preferenceClient = new CapturingHttpClient(PreferenceResponse);
        var gateway = CreateGateway(ResolverFor(StoreAToken, StoreBToken), preferenceClient, new CapturingHttpClient("{}"));

        await gateway.CreatePreferenceAsync(StoreA, NewPreferenceRequest());

        var body = Body(preferenceClient, 0);
        Assert.False(body.TryGetProperty("expiration_date_to", out var exp) && exp.ValueKind != System.Text.Json.JsonValueKind.Null);
        Assert.False(body.TryGetProperty("expires", out var e) && e.ValueKind == System.Text.Json.JsonValueKind.True);
    }
}
