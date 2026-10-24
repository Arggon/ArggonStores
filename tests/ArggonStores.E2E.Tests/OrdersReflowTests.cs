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

    // #824 QA P2: the order modal's header pushed the close button past the dialog's
    // right edge at 360px with 200% text, and the dialog scrolled sideways.
    [Theory]
    [InlineData(360)]
    [InlineData(412)]
    public async Task OrderModal_With200PercentText_HasNoHorizontalOverflowAndCloseButtonInView(int width)
    {
        await ConfigureApiBaseUrlAsync();
        await SeedOrderViaApiAsync();

        await Page.SetViewportSizeAsync(width, 800);
        await HardLoadAuthenticatedPageAsync("/inventory/orders");

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var card = Page.Locator("[data-testid^='order-card-']").First;
        await Expect(card).ToBeVisibleAsync(new() { Timeout = timeout });

        await Page.AddStyleTagAsync(new() { Content = "html{font-size:200% !important}" });
        await card.ClickAsync();

        var dialog = Page.GetByRole(AriaRole.Dialog);
        await Expect(dialog.GetByRole(AriaRole.Heading, new() { Name = "Detalles del pedido" }))
            .ToBeVisibleAsync(new() { Timeout = timeout });
        await Page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");

        var dialogOverflow = await dialog.EvaluateAsync<int>("d => d.scrollWidth - d.clientWidth");
        Assert.True(dialogOverflow <= 0, $"The order modal scrolls sideways by {dialogOverflow}px at {width}px with 200% text.");

        var pageOverflow = await Page.EvaluateAsync<int>(
            "() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(pageOverflow <= 0, $"Pedidos scrolls sideways by {pageOverflow}px with the modal open at {width}px.");

        // The close button must sit fully inside the viewport and the dialog, and stay a 44px target.
        var close = dialog.GetByRole(AriaRole.Button, new() { Name = "Cerrar", Exact = true });
        await Expect(close).ToBeVisibleAsync(new() { Timeout = timeout });
        var box = await close.EvaluateAsync<double[]>(
            "b => { const r = b.getBoundingClientRect(); const d = b.closest('[role=dialog]').getBoundingClientRect();" +
            " return [r.left, r.right, document.documentElement.clientWidth, d.left, d.right, r.width, r.height]; }");
        Assert.True(
            box[0] >= 0 && box[1] <= box[2] && box[0] >= box[3] && box[1] <= box[4] + 0.5,
            $"Close button [{box[0]:0}, {box[1]:0}] is outside the viewport (0..{box[2]:0}) or the dialog ({box[3]:0}..{box[4]:0}) at {width}px.");
        Assert.True(box[5] >= 44 && box[6] >= 44, $"Close button is {box[5]:0}x{box[6]:0}, under 44x44.");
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

        AssertNoContrastViolations(await table.RunAxe(ContrastOnly), "the orders table");
    }

    // Phone layout: the card actions ("Marcar como Pagado" on a pending order,
    // "Completar" on a paid one) must pass color-contrast too.
    [Fact]
    public async Task Orders_PhoneMarkPaidAndCompletarButtons_PassColorContrast()
    {
        await ConfigureApiBaseUrlAsync();
        await SeedOrderViaApiAsync();
        await SeedOrderViaApiAsync();

        await Page.SetViewportSizeAsync(360, 800);
        await HardLoadAuthenticatedPageAsync("/inventory/orders");

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var actions = Page.Locator("[data-testid^='order-actions-']");
        var markPaid = actions.GetByRole(AriaRole.Button, new() { Name = "Marcar como Pagado" });
        await Expect(markPaid.First).ToBeVisibleAsync(new() { Timeout = timeout });

        await markPaid.First.ClickAsync();
        await Expect(actions.GetByRole(AriaRole.Button, new() { Name = "Completar" }).First)
            .ToBeVisibleAsync(new() { Timeout = timeout });
        await Expect(markPaid.First).ToBeVisibleAsync(new() { Timeout = timeout });

        // Scan the card list (the parent of the order items), not the page shell.
        var list = Page.Locator("[data-testid^='order-item-']").First.Locator("xpath=..");
        AssertNoContrastViolations(await list.RunAxe(ContrastOnly), "the phone order cards");
    }

    private static readonly AxeRunOptions ContrastOnly = new()
    {
        RunOnly = new RunOnlyOptions { Type = "rule", Values = ["color-contrast"] },
    };

    private static void AssertNoContrastViolations(AxeResult results, string where)
    {
        var offenders = results.Violations.Where(v => v.Id == "color-contrast").ToArray();
        Assert.True(
            offenders.Length == 0,
            $"color-contrast on {where}:" + Environment.NewLine + string.Join(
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
