using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class SignalRJourneyTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string StoreSubdomain = "principal";
    private const string MilkBarcode = "7891234567890";
    private const string MilkName = "Leche Entera 1L";

    // Transport note (bug-firefox-pos-boot-killed-by-wasm-websocket-assert-err18):
    // the hub client deliberately excludes the WebSockets transport — the WASM
    // WebSocket path asserts "ERR18: expected ws instance" on Firefox and aborts
    // the whole .NET runtime. The client negotiates Server-Sent Events, so the
    // journey asserts the observable push contract instead of ws frames: the hub
    // reaches Connected ("En vivo" chip), the sidebar settles, and a storefront
    // order created over the API appears IN PLACE (no reload) via the push.
    [Fact]
    public async Task NewStorefrontOrder_AppearsInPendingOrdersSidebar_OverHubPush()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        var sidebar = Page.Locator("#pos-pending-orders-sidebar");
        await Expect(sidebar).ToBeVisibleAsync();
        await Expect(sidebar.GetByText("Cargando...")).ToHaveCountAsync(0);

        // The sidebar connects to /hubs/orders once it mounts. Wait for the hub to
        // reach Connected (the "En vivo" chip) AND for the initial list to settle
        // (stable across polls) so a brand new order can only appear via the
        // orderChanged push, never a page reload.
        var liveChip = Page.GetByRole(AriaRole.Status, new() { Name = "Actualizaciones de pedidos en vivo activas" });
        await Expect(liveChip).ToBeVisibleAsync(new() { Timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds });
        await WaitForStableSidebarAsync(sidebar, "The pending-orders list did not settle after the hub connected.");

        // Marker proves the sidebar updates in place: a reload would destroy it.
        await Page.EvaluateAsync("window.__e2eSidebarNoReload = true;");
        var orderIdsBefore = await ReadSidebarOrderIdsAsync(sidebar);

        var order = await CreateStorefrontOrderAsync();

        var orderIdPrefix = $"#{order.Id.ToString()[..8]}";
        await Expect(sidebar.GetByText(orderIdPrefix, new() { Exact = true }))
            .ToBeVisibleAsync(new() { Timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds });

        Assert.DoesNotContain(orderIdPrefix, orderIdsBefore);
        var noReload = await Page.EvaluateAsync<bool>("window.__e2eSidebarNoReload === true");
        Assert.True(noReload, "The page reloaded; the sidebar update must arrive over the live hub push.");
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
        var deadline = DateTime.UtcNow + E2EAppHostFixture.AssertionTimeout;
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
        var deadline = DateTime.UtcNow + E2EAppHostFixture.AssertionTimeout;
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
