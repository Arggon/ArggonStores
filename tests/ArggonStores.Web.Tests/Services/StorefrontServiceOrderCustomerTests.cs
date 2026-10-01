using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// bug-storefront-signed-in-orders-saved-as-guest: order creation must carry the customer
/// bearer when the shopper has a session, so POST /api/storefront/orders resolves
/// StorefrontController.TryGetCustomerId() and persists the order linked to the customer
/// (visible in GET /api/account/orders). Guest checkout keeps calling the anonymous
/// overload exactly as before.
/// </summary>
public class StorefrontServiceOrderCustomerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Skip,
    };

    private static CreateOrderRequest OrderRequest(Guid cartId) => new()
    {
        CartId = cartId,
        CustomerName = "Ana",
        CustomerEmail = "ana@test.com",
        FulfillmentMethod = "Pickup",
    };

    private static StorefrontService CreateService(IApiClient apiClient) =>
        new(apiClient, new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance));

    [Fact]
    public async Task CreateOrderAsCustomerAsync_SendsBearerHeaderToOrdersEndpoint()
    {
        var api = new Mock<IApiClient>();
        var service = CreateService(api.Object);
        var request = OrderRequest(Guid.NewGuid());

        api.Setup(a => a.PublicPostWithHeadersAsync<EcommerceOrderDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EcommerceOrderDto { Id = Guid.NewGuid() });

        await service.CreateOrderAsCustomerAsync(request, "customer-token", "tienda");

        api.Verify(a => a.PublicPostWithHeadersAsync<EcommerceOrderDto>(
            "/api/storefront/orders?subdomain=tienda",
            request,
            It.Is<Dictionary<string, string>>(headers =>
                headers.Count == 1 && headers["Authorization"] == "Bearer customer-token"),
            It.IsAny<CancellationToken>()), Times.Once);
        // The anonymous overload must never be the one carrying the signed-in session.
        api.Verify(a => a.PublicPostAsync<EcommerceOrderDto>(
            It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateOrderAsync_Guest_SendsNoAuthorizationHeader()
    {
        var api = new Mock<IApiClient>();
        var service = CreateService(api.Object);
        var request = OrderRequest(Guid.NewGuid());

        api.Setup(a => a.PublicPostAsync<EcommerceOrderDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EcommerceOrderDto { Id = Guid.NewGuid() });

        await service.CreateOrderAsync(request, "tienda");

        api.Verify(a => a.PublicPostAsync<EcommerceOrderDto>(
            "/api/storefront/orders?subdomain=tienda", request, It.IsAny<CancellationToken>()), Times.Once);
        api.Verify(a => a.PublicPostWithHeadersAsync<EcommerceOrderDto>(
            It.IsAny<string>(), It.IsAny<object>(), It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateOrderAsCustomerAsync_OnTheWire_AttachesBearerAuthorization()
    {
        var handler = new RecordingHandler();
        var service = CreateServiceWithRealApiClient(handler);

        await service.CreateOrderAsCustomerAsync(OrderRequest(Guid.NewGuid()), "customer-token", "tienda");

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("/api/storefront/orders?subdomain=tienda", sent.RequestUri?.PathAndQuery);
        Assert.Equal("Bearer customer-token", sent.Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task CreateOrderAsync_OnTheWire_HasNoAuthorizationHeader()
    {
        var handler = new RecordingHandler();
        var service = CreateServiceWithRealApiClient(handler);

        await service.CreateOrderAsync(OrderRequest(Guid.NewGuid()), "tienda");

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("/api/storefront/orders?subdomain=tienda", sent.RequestUri?.PathAndQuery);
        Assert.Null(sent.Headers.Authorization);
    }

    // Real ApiClient + StorefrontService over a recording handler: proves the bearer
    // actually leaves the client, not only that the service calls the right overload.
    private static StorefrontService CreateServiceWithRealApiClient(RecordingHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        // Guest staff state: the staff bearer is absent, so any Authorization header on
        // the wire can only come from the customer token under test.
        var authState = Mock.Of<IAuthState>();
        var provider = new ServiceCollection().AddSingleton(authState).BuildServiceProvider();
        var tokenManager = new TokenManager(http, provider, JsonOptions, new FakeCrossTabLock());
        var apiClient = new ApiClient(http, JsonOptions, authState, new TestNavigationManager(), tokenManager);
        return CreateService(apiClient);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = JsonContent.Create(
                    new EcommerceOrderDto { Id = Guid.NewGuid(), OrderToken = "tok", Status = "PendingPayment", PaymentStatus = "pending" },
                    options: JsonOptions),
            });
        }
    }

    private sealed class TestNavigationManager : Microsoft.AspNetCore.Components.NavigationManager
    {
        public TestNavigationManager() => Initialize("http://localhost/", "http://localhost/");
    }
}
