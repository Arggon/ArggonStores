using System.Reflection;
using System.Text.Json;
using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ArggonStores.Web.Tests.Common;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Pages;

// Task sweep-stale-guest-order-tokens-from-localstorage: guest order tokens are
// stored as {token, createdAt} envelopes (same order_token_{id} key) so a
// storefront-boot sweep can drop entries of abandoned pending-payment orders.
// Legacy plain-token entries stay consumable via the payment-return path.
public class StorefrontOrderTokenSweepTest : BunitContext
{
    private const string Subdomain = "mi-tienda";
    private const double SevenDaysMs = 7 * 24 * 60 * 60 * 1000d;

    private readonly Mock<IMarketplaceClientService> _marketplaceService;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;

    public StorefrontOrderTokenSweepTest()
    {
        _marketplaceService = new Mock<IMarketplaceClientService>();
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain },
                false, false, null, false));

        _storefrontService = new Mock<IStorefrontService>();
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                new List<StorefrontCategoryDto>(), false, false, null, false));
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicCartDto { Id = Guid.NewGuid() });
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = new[] { MakeProduct("Manzanas") }.ToList().AsReadOnly(),
                    PageSize = 24,
                    TotalCount = 1,
                },
                false, false, null, false));

        _cartState = new Mock<IStorefrontCartState>();
        _cartState.Setup(c => c.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTotal()).Returns(0m);

        this.RegisterStorefrontServices(
            _marketplaceService.Object, _storefrontService.Object, _cartState.Object);
    }

    private IRenderedComponent<Storefront> RenderStorefront()
    {
        return Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
    }

    // HandleOrderCreated is private (child → parent EventCallback); tests drive it
    // through reflection exactly as StorefrontCheckout would invoke it.
    private Task InvokeHandleOrderCreatedAsync(IRenderedComponent<Storefront> cut, StorefrontCheckoutOrderCreated created)
    {
        var method = typeof(Storefront).GetMethod(
            "HandleOrderCreated",
            BindingFlags.Instance | BindingFlags.NonPublic,
            new[] { typeof(StorefrontCheckoutOrderCreated) });
        Assert.NotNull(method);
        return (Task)method!.Invoke(cut.Instance, new object?[] { created })!;
    }

    // The boot sweep runs the storage.js module function with the 7-day TTL.
    [Fact]
    public void StorefrontBoot_InvokesSweepWithRetentionWindow()
    {
        var module = JSInterop.SetupModule("./js/storage.js");
        module.Setup<int>("sweepStaleOrderTokens", SevenDaysMs).SetResult(0);

        var cut = RenderStorefront();

        // Wait for OnInitializedAsync's sweep to reach the module invocation.
        cut.WaitForAssertion(() =>
        {
            var invocations = JSInterop.Invocations["sweepStaleOrderTokens"].ToList();
            Assert.Single(invocations);
            Assert.Equal(SevenDaysMs, invocations[0].Arguments[0]);
        });
    }

    // New orders persist the envelope {token, createdAt} under the same key — and
    // the envelope round-trips back through ExtractToken.
    [Fact]
    public async Task HandleOrderCreated_WritesEnvelopeWithTokenAndCreatedAt()
    {
        var orderId = Guid.NewGuid();
        var cut = RenderStorefront();

        await InvokeHandleOrderCreatedAsync(cut, new StorefrontCheckoutOrderCreated(
            new EcommerceOrderDto { Id = orderId, OrderToken = "tok-new" },
            InitPoint: null,
            PreferenceError: null));

        var invocation = JSInterop.Invocations["localStorage.setItem"].Single();
        Assert.Equal($"order_token_{orderId}", invocation.Arguments[0]);

        var stored = Assert.IsType<string>(invocation.Arguments[1]);
        var envelope = JsonDocument.Parse(stored).RootElement;
        Assert.Equal("tok-new", envelope.GetProperty("token").GetString());
        var createdAt = envelope.GetProperty("createdAt").GetDateTimeOffset();
        Assert.InRange(createdAt, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));

        // The consumption path reads the envelope back as the bare token.
        Assert.Equal("tok-new", OrderTokenStorage.ExtractToken(stored));
    }

    // Backward compatibility: an envelope entry is consumable on the payment return —
    // the inner token (not the JSON) reaches GetOrderStatusAsync. Designer P3 (#887):
    // Paid keeps the token (hard-refresh receipt); Failed still removes the exact key.
    [Fact]
    public async Task PaymentReturnWithEnvelopeEntry_UsesInnerToken_AndRemovesOnFailedStatus()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        var envelope = OrderTokenStorage.ToStorageValue("tok-env", DateTimeOffset.UtcNow);
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult(envelope);
        JSInterop.SetupVoid("sessionStorage.setItem", _ => true).SetVoidResult();
        JSInterop.SetupVoid("sessionStorage.removeItem", _ => true).SetVoidResult();
        JSInterop.SetupVoid("localStorage.removeItem", _ => true).SetVoidResult();
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-env", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto { Id = orderId, OrderToken = "tok-env", PaymentStatus = "Failed" },
                false, false, null, false));

        Nav_NavigateTo($"/?orderId={orderId}&paymentStatus=failed");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Estado del pedido", cut.Markup));

        _storefrontService.Verify(s => s.GetOrderStatusAsync("tok-env", It.IsAny<CancellationToken>()), Times.Once);
        var invocations = JSInterop.Invocations["localStorage.removeItem"].ToList();
        Assert.Single(invocations);
        Assert.Equal(tokenKey, Assert.IsType<string>(invocations[0].Arguments[0]));
    }

    [Fact]
    public void PaymentReturnWithEnvelopeEntry_Paid_KeepsToken()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        var envelope = OrderTokenStorage.ToStorageValue("tok-env", DateTimeOffset.UtcNow);
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult(envelope);
        JSInterop.SetupVoid("sessionStorage.setItem", _ => true).SetVoidResult();
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-env", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto { Id = orderId, OrderToken = "tok-env", PaymentStatus = "Paid" },
                false, false, null, false));

        Nav_NavigateTo($"/?orderId={orderId}&paymentStatus=approved");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Pago confirmado", cut.Markup));
        _storefrontService.Verify(s => s.GetOrderStatusAsync("tok-env", It.IsAny<CancellationToken>()), Times.Once);
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "localStorage.removeItem");
    }

    // Backward compatibility: a LEGACY plain-token entry still reaches
    // GetOrderStatusAsync unchanged after the envelope format landed.
    [Fact]
    public void PaymentReturnWithLegacyPlainToken_StillConsumable()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-legacy");
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-legacy", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto { Id = orderId, OrderToken = "tok-legacy", PaymentStatus = "Approved" },
                false, false, null, false));

        Nav_NavigateTo($"/?orderId={orderId}&paymentStatus=approved");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Estado del pedido", cut.Markup));
        _storefrontService.Verify(
            s => s.GetOrderStatusAsync("tok-legacy", It.IsAny<CancellationToken>()), Times.Once);
    }

    // A corrupt envelope is neither a token nor a legacy entry: the status lookup
    // is skipped (and no removeItem happens — the sweep owns stale-entry removal).
    // Without a resolvable token the return shows the neutral not-found state
    // (bug-storefront-payment-return-fake-success).
    [Fact]
    public void PaymentReturnWithCorruptEnvelope_SkipsStatusLookup()
    {
        var orderId = Guid.NewGuid();
        JSInterop.Setup<string>("localStorage.getItem", $"order_token_{orderId}").SetResult("{\"token\": truncated");

        Nav_NavigateTo($"/?orderId={orderId}&paymentStatus=approved");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("No encontramos este pedido", cut.Markup));
        _storefrontService.Verify(
            s => s.GetOrderStatusAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "localStorage.removeItem");
    }

    // Extraction rules at the unit level: envelope, legacy, empty, corrupt.
    [Fact]
    public void ExtractToken_HandlesBothStorageShapes()
    {
        Assert.Equal("tok", OrderTokenStorage.ExtractToken(OrderTokenStorage.ToStorageValue("tok", DateTimeOffset.UtcNow)));
        Assert.Equal("tok-legacy", OrderTokenStorage.ExtractToken("tok-legacy"));
        Assert.Null(OrderTokenStorage.ExtractToken(null));
        Assert.Null(OrderTokenStorage.ExtractToken(""));
        Assert.Null(OrderTokenStorage.ExtractToken("{\"createdAt\":\"2026-01-01T00:00:00Z\"}")); // no token
        Assert.Null(OrderTokenStorage.ExtractToken("{not json"));
    }

    private void Nav_NavigateTo(string relativeUri) =>
        Services.GetRequiredService<NavigationManager>().NavigateTo(relativeUri, forceLoad: false);
}
