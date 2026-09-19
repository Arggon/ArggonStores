using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class SignalRJourneyTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string StoreSubdomain = "principal";
    private const string MilkBarcode = "7891234567890";
    private const string MilkName = "Whole Milk 1L";

    [Fact]
    public async Task NewStorefrontOrder_AppearsInPendingOrdersSidebar_OverWebSocket()
    {
        var hubWebSocket = CaptureOrdersHubWebSocket();

        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        var sidebar = Page.Locator("#pos-pending-orders-sidebar");
        await Expect(sidebar).ToBeVisibleAsync();
        await Expect(sidebar.GetByText("Cargando...")).ToHaveCountAsync(0);

        // The sidebar connects to /hubs/orders over a real WebSocket once it mounts. Wait for
        // that connection AND for the initial list to settle (stable across polls) so a brand
        // new order can only appear via the orderChanged push, never a page reload.
        await WaitUntilAsync(
            () => hubWebSocket.IsConnected,
            "The POS pending-orders sidebar did not establish its /hubs/orders WebSocket connection.");
        await WaitForStableSidebarAsync(sidebar, "The pending-orders list did not settle after the hub connected.");

        // Marker proves the sidebar updates in place: a reload would destroy it.
        await Page.EvaluateAsync("window.__e2eSidebarNoReload = true;");
        var orderIdsBefore = await ReadSidebarOrderIdsAsync(sidebar);

        var order = await CreateStorefrontOrderAsync();

        await WaitUntilAsync(
            () => hubWebSocket.ReceivedOrderChangedFrame,
            "No OrderChanged frame was received on the /hubs/orders WebSocket after creating the order.");

        var orderIdPrefix = $"#{order.Id.ToString()[..8]}";
        await Expect(sidebar.GetByText(orderIdPrefix, new() { Exact = true }))
            .ToBeVisibleAsync(new() { Timeout = (float)E2EAppHostFixture.DefaultTimeout.TotalMilliseconds });

        Assert.DoesNotContain(orderIdPrefix, orderIdsBefore);
        var noReload = await Page.EvaluateAsync<bool>("window.__e2eSidebarNoReload === true");
        Assert.True(noReload, "The page reloaded; the sidebar update must arrive over the live WebSocket.");
    }

    private WebSocketCapture CaptureOrdersHubWebSocket()
    {
        var capture = new WebSocketCapture();
        Page.WebSocket += (_, webSocket) =>
        {
            if (webSocket.Url.Contains("/hubs/orders"))
            {
                capture.Attach(webSocket);
            }
        };
        return capture;
    }

    private async Task<CreatedOrder> CreateStorefrontOrderAsync()
    {
        var productId = await ResolveMilkProductIdAsync();
        var cartId = await CreateCartAsync(productId);

        var requestBody = new
        {
            cartId,
            customerName = $"E2E SignalR {Guid.NewGuid():N}",
            customerEmail = "e2e-signalr@example.com",
            customerPhone = "5550000000",
            fulfillmentMethod = "Pickup",
        };

        using var response = await Fixture.ApiClient.PostAsJsonAsync(
            $"/api/storefront/orders?subdomain={StoreSubdomain}", requestBody);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.IsSuccessStatusCode,
            $"Creating the storefront order failed: {(int)response.StatusCode} {response.StatusCode}: {body}");

        var created = JsonSerializer.Deserialize<CreatedOrder>(body, JsonSerializerOptions.Web);
        Assert.NotNull(created);
        return created;
    }

    private async Task<Guid> ResolveMilkProductIdAsync()
    {
        using var response = await Fixture.ApiClient.GetAsync(
            $"/api/storefront/products?subdomain={StoreSubdomain}&search={Uri.EscapeDataString(MilkName)}");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"Listing storefront products failed: {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<ProductPage>(body, JsonSerializerOptions.Web);
        Assert.NotNull(page);
        var milk = page.Items.FirstOrDefault(p => p.Barcode == MilkBarcode);
        Assert.NotNull(milk);
        return milk.Id;
    }

    private async Task<Guid> CreateCartAsync(Guid productId)
    {
        var requestBody = new
        {
            items = new[] { new { productId, quantity = 1 } },
        };

        using var response = await Fixture.ApiClient.PostAsJsonAsync(
            $"/api/storefront/carts?subdomain={StoreSubdomain}", requestBody);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.IsSuccessStatusCode,
            $"Creating the storefront cart failed: {(int)response.StatusCode} {response.StatusCode}: {body}");

        var cart = JsonSerializer.Deserialize<CartDto>(body, JsonSerializerOptions.Web);
        Assert.NotNull(cart);
        Assert.NotEqual(Guid.Empty, cart.Id);
        return cart.Id;
    }

    private static async Task<IReadOnlyList<string>> ReadSidebarOrderIdsAsync(ILocator sidebar)
    {
        var texts = await sidebar.Locator("p.font-mono").AllInnerTextsAsync();
        return texts.Select(t => t.Trim()).Where(t => t.StartsWith('#')).ToList();
    }

    private static async Task WaitForStableSidebarAsync(ILocator sidebar, string failureMessage)
    {
        var deadline = DateTime.UtcNow + E2EAppHostFixture.DefaultTimeout;
        while (true)
        {
            var first = await ReadSidebarOrderIdsAsync(sidebar);
            await Task.Delay(300);
            var second = await ReadSidebarOrderIdsAsync(sidebar);
            if (first.SequenceEqual(second))
            {
                return;
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException(failureMessage);
            }
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string failureMessage)
    {
        var deadline = DateTime.UtcNow + E2EAppHostFixture.DefaultTimeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(250);
        }

        throw new TimeoutException(failureMessage);
    }

    private sealed class WebSocketCapture
    {
        private readonly List<string> _frames = [];
        private IWebSocket? _webSocket;

        public void Attach(IWebSocket webSocket)
        {
            _webSocket = webSocket;
            webSocket.FrameReceived += (_, frame) =>
            {
                if (frame.Text is not null)
                {
                    _frames.Add(frame.Text);
                }
            };
        }

        public bool IsConnected => _webSocket is { IsClosed: false };

        public bool ReceivedOrderChangedFrame => _frames.Any(f => f.Contains("OrderChanged"));
    }

    private sealed record CreatedOrder(
        Guid Id,
        string? OrderToken,
        string Status,
        string PaymentStatus,
        decimal Total,
        DateTimeOffset CreatedAt);

    private sealed record CartDto(Guid Id);

    private sealed record ProductPage(IReadOnlyList<ProductHit> Items);

    private sealed record ProductHit(Guid Id, string Name, string Barcode);
}
