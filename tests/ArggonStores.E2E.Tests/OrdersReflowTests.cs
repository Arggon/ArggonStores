using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// Regression coverage for #804 (Pedidos at 200% text): at 360 and 412px phone viewports
// with 200% text, /inventory/orders must reflow without a horizontal page scroll
// (WCAG 1.4.10), and the "Marcar como Pagado" button and the "Pagada" status pill must
// pass axe color-contrast (WCAG 1.4.3). 200% text is simulated by doubling the root
// font size, as in StoreSettingsReflowTests. The seeder creates no storefront orders,
// so each test seeds its own through the anonymous storefront API (same path as
// KeyboardEnterActivationTests).
[Trait("Category", "E2E")]
public sealed class OrdersReflowTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    [Theory]
    [InlineData(360)]
    [InlineData(412)]
    public async Task Orders_With200PercentText_HasNoHorizontalOverflow(int width)
    {
        await ConfigureApiBaseUrlAsync();
        await SeedOrderViaApiAsync();

        await Page.SetViewportSizeAsync(width, 800);
        await HardLoadAuthenticatedPageAsync("/inventory/orders");

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        await Expect(Page.Locator("[data-testid^='order-card-']").First)
            .ToBeVisibleAsync(new() { Timeout = timeout });

        await Page.AddStyleTagAsync(new() { Content = "html{font-size:200% !important}" });
        await Page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");

        var overflow = await Page.EvaluateAsync<int>(
            "() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 0, $"Pedidos scrolls sideways by {overflow}px at {width}px with 200% text.");
    }

    [Fact]
    public async Task Orders_MarkPaidButtonAndPagadaPill_PassColorContrast()
    {
        await ConfigureApiBaseUrlAsync();
        await SeedOrderViaApiAsync();
        await SeedOrderViaApiAsync();

        await Page.SetViewportSizeAsync(1280, 900);
        await HardLoadAuthenticatedPageAsync("/inventory/orders");

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var table = Page.Locator("table[data-testid='orders-table-desktop']");
        var markPaid = table.GetByRole(AriaRole.Button, new() { Name = "Marcar como Pagado" });
        await Expect(markPaid.First).ToBeVisibleAsync(new() { Timeout = timeout });

        await markPaid.First.ClickAsync();
        // One seeded order is now Paid (Pagada pill); the other still shows the button.
        await Expect(table.GetByText("Pagada", new() { Exact = true }).First)
            .ToBeVisibleAsync(new() { Timeout = timeout });
        await Expect(markPaid.First).ToBeVisibleAsync(new() { Timeout = timeout });

        var results = await table.RunAxe(new AxeRunOptions
        {
            RunOnly = new RunOnlyOptions { Type = "rule", Values = ["color-contrast"] },
        });

        var offenders = results.Violations.Where(v => v.Id == "color-contrast").ToArray();
        Assert.True(
            offenders.Length == 0,
            "color-contrast on the orders table:" + Environment.NewLine + string.Join(
                Environment.NewLine,
                offenders.SelectMany(v => v.Nodes).Select(n => $"  {n.Html}")));
    }

    private async Task SeedOrderViaApiAsync()
    {
        var accessToken = await LoginForAccessTokenAsync();

        using var products = new HttpRequestMessage(
            HttpMethod.Get, "/api/products?search=7891234567890&page=1&pageSize=1");
        products.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var productsResponse = await Fixture.ApiClient.SendAsync(products);
        await EnsureSuccessAsync(productsResponse, "GET /api/products");
        var product = (await productsResponse.Content.ReadFromJsonAsync<ProductsPage>(JsonWeb))?.Items.FirstOrDefault()
            ?? throw new InvalidOperationException("Seeded product 7891234567890 not found via GET /api/products.");

        const string Subdomain = "principal";
        using var cartResponse = await Fixture.ApiClient.PostAsJsonAsync(
            $"/api/storefront/carts?subdomain={Subdomain}",
            new { cartId = (Guid?)null, items = new[] { new { productId = product.Id, quantity = 1m } } },
            JsonWeb);
        await EnsureSuccessAsync(cartResponse, "POST /api/storefront/carts");
        var cart = await cartResponse.Content.ReadFromJsonAsync<CartRef>(JsonWeb)
            ?? throw new InvalidOperationException("POST /api/storefront/carts returned no cart.");

        using var orderResponse = await Fixture.ApiClient.PostAsJsonAsync(
            $"/api/storefront/orders?subdomain={Subdomain}",
            new { cartId = cart.Id, customerName = "Cliente E2E", customerEmail = "e2e-orders-reflow@example.com", fulfillmentMethod = "Pickup" },
            JsonWeb);
        await EnsureSuccessAsync(orderResponse, "POST /api/storefront/orders");
    }

    // Per-call X-Forwarded-For partition plus 429 retry, same as KeyboardEnterActivationTests.
    private async Task<string> LoginForAccessTokenAsync()
    {
        var forwardedFor = $"10.0.0.{Random.Shared.Next(2, 255)}";
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = JsonContent.Create(new { username = "admin", password = "admin123" }),
            };
            request.Headers.Add("X-Forwarded-For", forwardedFor);

            using var response = await Fixture.ApiClient.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                var login = await response.Content.ReadFromJsonAsync<LoginResponseDto>();
                return login?.AccessToken
                    ?? throw new InvalidOperationException("API login response lacked an access token.");
            }

            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && attempt < 5)
            {
                await Task.Delay(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(15));
                continue;
            }

            await EnsureSuccessAsync(response, "POST /api/auth/login");
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, string call)
    {
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"{call} failed with {(int)response.StatusCode}: {body}");
        }
    }

    private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

    private sealed record ProductsPage(List<ProductRef> Items);

    private sealed record ProductRef(Guid Id, string Name, decimal Price);

    private sealed record CartRef(Guid Id);

    private sealed record LoginResponseDto(string AccessToken, string RefreshToken);
}
