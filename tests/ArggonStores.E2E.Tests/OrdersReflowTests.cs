using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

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

        var mainOverflow = await Page.EvaluateAsync<int>(
            "() => { const main = document.querySelector('main'); return main ? main.scrollWidth - main.clientWidth : 0; }");
        Assert.True(mainOverflow <= 0, $"Pedidos' main scroll container overflows sideways by {mainOverflow}px at {width}px with 200% text.");
    }

    [Theory]
    [InlineData(360)]
    [InlineData(412)]
    public async Task Orders_AttentionOrder_With200PercentText_HasNoInternalOverflow(int width)
    {
        await ConfigureApiBaseUrlAsync();
        await SeedAttentionOrderAsync();

        await Page.SetViewportSizeAsync(width, 800);
        await HardLoadAuthenticatedPageAsync("/inventory/orders");

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        await Expect(Page.Locator("[data-testid^='order-card-']").First)
            .ToBeVisibleAsync(new() { Timeout = timeout });
        var badge = Page.Locator("[data-testid^='order-attention-badge-mobile-']").First;
        await Expect(badge).ToBeVisibleAsync(new() { Timeout = timeout });

        await Page.AddStyleTagAsync(new() { Content = "html{font-size:200% !important}" });
        await Page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");

        var overflow = await Page.EvaluateAsync<int[]>(
            """
            () => {
              const badge = document.querySelector("[data-testid^='order-attention-badge-mobile-']");
              const card = badge.closest("[data-testid^='order-item-']");
              const main = document.querySelector('main');
              return [
                main ? main.scrollWidth - main.clientWidth : 0,
                document.documentElement.scrollWidth - document.documentElement.clientWidth,
                Math.ceil(badge.getBoundingClientRect().right - card.getBoundingClientRect().right),
              ];
            }
            """);
        Assert.True(overflow[0] <= 0, $"Pedidos' main scroll container overflows sideways by {overflow[0]}px at {width}px with 200% text.");
        Assert.True(overflow[1] <= 0, $"Pedidos scrolls sideways by {overflow[1]}px at {width}px with 200% text.");
        Assert.True(overflow[2] <= 0, $"The attention badge paints {overflow[2]}px past its order card at {width}px with 200% text.");
    }

    [Theory]
    [InlineData(1024, 100)]
    [InlineData(1024, 200)]
    [InlineData(1280, 100)]
    [InlineData(1280, 200)]
    public async Task Orders_AttentionPills_StayInsideTheirEstadoCell(int width, int textScalePercent)
    {
        await ConfigureApiBaseUrlAsync();
        await SeedAttentionOrderAsync();

        await Page.SetViewportSizeAsync(width, 900);
        await HardLoadAuthenticatedPageAsync("/inventory/orders");

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var table = Page.Locator("table[data-testid='orders-table-desktop']");
        await Expect(table).ToBeVisibleAsync(new() { Timeout = timeout });
        await Expect(table.Locator("[data-testid^='order-attention-badge-desktop-']").First)
            .ToBeVisibleAsync(new() { Timeout = timeout });

        if (textScalePercent != 100)
        {
            await Page.AddStyleTagAsync(new() { Content = $"html{{font-size:{textScalePercent}% !important}}" });
            await Page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
        }

        var worst = await Page.EvaluateAsync<double>(
            """
            () => {
              const table = document.querySelector("table[data-testid='orders-table-desktop']");
              let worst = -Infinity;
              for (const row of table.querySelectorAll('tbody tr')) {
                const cell = row.children[2];
                const cellRight = cell.getBoundingClientRect().right;
                for (const pill of cell.querySelectorAll('span')) {
                  worst = Math.max(worst, pill.getBoundingClientRect().right - cellRight);
                }
              }
              return Number.isFinite(worst) ? worst : -1;
            }
            """);
        Assert.True(worst <= 0, $"A Pedidos status/attention pill paints {worst}px past its Estado cell at {width}px with {textScalePercent}% text.");
    }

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
        await Expect(table.GetByText("Pagada", new() { Exact = true }).First)
            .ToBeVisibleAsync(new() { Timeout = timeout });
        await Expect(markPaid.First).ToBeVisibleAsync(new() { Timeout = timeout });

        AssertNoContrastViolations(await table.RunAxe(ContrastOnly), "the orders table");
    }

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

    private async Task<Guid> SeedOrderViaApiAsync()
    {
        var accessToken = await LoginForAccessTokenAsync();

        using var products = new HttpRequestMessage(
            HttpMethod.Get, "/api/products?search=7891234567890&page=1&pageSize=1");
        products.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        products.Headers.Add("X-Forwarded-For", RateLimitPartitionIp);
        using var productsResponse = await Fixture.ApiClient.SendAsync(products);
        await EnsureSuccessAsync(productsResponse, "GET /api/products");
        var product = (await productsResponse.Content.ReadFromJsonAsync<ProductsPage>(JsonWeb))?.Items.FirstOrDefault()
            ?? throw new InvalidOperationException("Seeded product 7891234567890 not found via GET /api/products.");

        const string Subdomain = "principal";
        using var cartRequest = new HttpRequestMessage(
            HttpMethod.Post, $"/api/storefront/carts?subdomain={Subdomain}")
        {
            Content = JsonContent.Create(
                new { cartId = (Guid?)null, items = new[] { new { productId = product.Id, quantity = 1m } } },
                options: JsonWeb),
        };
        cartRequest.Headers.Add("X-Forwarded-For", RateLimitPartitionIp);
        using var cartResponse = await Fixture.ApiClient.SendAsync(cartRequest);
        await EnsureSuccessAsync(cartResponse, "POST /api/storefront/carts");
        var cart = await cartResponse.Content.ReadFromJsonAsync<CartRef>(JsonWeb)
            ?? throw new InvalidOperationException("POST /api/storefront/carts returned no cart.");

        for (var attempt = 0; ; attempt++)
        {
            using var orderRequest = new HttpRequestMessage(
                HttpMethod.Post, $"/api/storefront/orders?subdomain={Subdomain}")
            {
                Content = JsonContent.Create(
                    new
                    {
                        cartId = cart.Id,
                        customerName = "Cliente E2E",
                        customerEmail = "e2e-orders-reflow@example.com",
                        fulfillmentMethod = "Pickup",
                        dataTransferConsentVersion = await ReadDataTransferConsentVersionAsync(),
                    },
                    options: JsonWeb),
            };
            orderRequest.Headers.Add("X-Forwarded-For", RateLimitPartitionIp);
            using var orderResponse = await Fixture.ApiClient.SendAsync(orderRequest);

            if (orderResponse.IsSuccessStatusCode)
            {
                var created = await orderResponse.Content.ReadFromJsonAsync<JsonElement>(JsonWeb);
                if (!created.TryGetProperty("id", out var idElement) || !Guid.TryParse(idElement.GetString(), out var orderId))
                {
                    throw new InvalidOperationException("POST /api/storefront/orders returned no order id.");
                }

                return orderId;
            }

            if (orderResponse.StatusCode == System.Net.HttpStatusCode.TooManyRequests && attempt < 3)
            {
                var retryAfter = orderResponse.Headers.RetryAfter?.Delta
                    ?? (orderResponse.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow)
                    ?? TimeSpan.FromSeconds(15);
                await Task.Delay(retryAfter);
                continue;
            }

            await EnsureSuccessAsync(orderResponse, "POST /api/storefront/orders");
        }
    }

    private static readonly Regex OrdersListUrl = new(@"/api/storefront/orders\?page=\d+", RegexOptions.Compiled);

    private static readonly SemaphoreSlim AttentionSeedLock = new(1, 1);
    private static string? _attentionListPayload;

    private async Task SeedAttentionOrderAsync()
    {
        var payload = _attentionListPayload;
        if (payload is null)
        {
            await AttentionSeedLock.WaitAsync();
            try
            {
                payload = _attentionListPayload ??= await BuildAttentionListPayloadAsync();
            }
            finally
            {
                AttentionSeedLock.Release();
            }
        }

        await Page.RouteAsync(OrdersListUrl, route => route.FulfillAsync(new()
        {
            Status = 200,
            ContentType = "application/json",
            Body = payload,
        }));
    }

    private async Task<string> BuildAttentionListPayloadAsync()
    {
        var orderId = await SeedOrderViaApiAsync();

        var accessToken = await LoginForAccessTokenAsync();
        using var listRequest = new HttpRequestMessage(
            HttpMethod.Get, "/api/storefront/orders?page=1&pageSize=20");
        listRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        listRequest.Headers.Add("X-Forwarded-For", RateLimitPartitionIp);
        using var listResponse = await Fixture.ApiClient.SendAsync(listRequest);
        await EnsureSuccessAsync(listResponse, "GET /api/storefront/orders");

        var root = JsonNode.Parse(await listResponse.Content.ReadAsStringAsync())
            ?? throw new InvalidOperationException("GET /api/storefront/orders returned no JSON.");
        var items = root["items"]?.AsArray()
            ?? throw new InvalidOperationException("GET /api/storefront/orders returned no items array.");
        var target = items.FirstOrDefault(item =>
                item is not null
                && Guid.TryParse(item["id"]?.GetValue<string>(), out var id)
                && id == orderId)
            ?? throw new InvalidOperationException($"The seeded order {orderId} is missing from the staff orders page.");

        target["attentionReason"] = "RefundRequired";
        target["needsAttention"] = true;
        target["attentionRaisedAt"] = DateTimeOffset.UtcNow;

        return root.ToJsonString();
    }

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
