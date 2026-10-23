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
}
