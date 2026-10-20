using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// Regression coverage for bug-app-enter-key-activation-blocked: barcode.js used to
// preventDefault() every Enter outside editable elements before the browser could run
// its default activation, so a focused button/link never responded to Enter in the POS
// and Manager layouts (Space still worked). The activation tests below drive the
// keyboard only — focus the control, press Enter — because the rest of the suite clicks
// with the mouse and could not catch this. The scanner test pins the other half of the
// rule: a scanner burst's Enter still commits the scan and must not activate the
// focused control.
[Trait("Category", "E2E")]
public sealed class KeyboardEnterActivationTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string MilkBarcode = "7891234567890";
    private const string MilkName = "Leche Entera 1L";
    private const string SkimmedMilkBarcode = "4001234567890";
    private const string SkimmedMilkName = "Leche Descremada 1L";

    // barcode.js classifies a burst by real inter-key timing (< 50 ms gaps): a stalled
    // keystroke under load splits it and only the tail is dispatched (observed: a 73 ms
    // gap during WASM boot dispatched "7890" instead of the full barcode). The burst
    // stays real keyboard input; the helper just retries a burst that produced no
    // product, and the module resets its buffer after 150 ms of silence so a retry
    // starts clean.
    private const int BurstAttempts = 3;
    private const float BurstAttemptTimeoutMs = 5_000;

    private static float Timeout => (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;

    [Fact]
    public async Task EnterOnFocusedPosHeaderLink_NavigatesToManager()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        var inventoryLink = Page.GetByLabel("Gestión de Inventario");
        await Expect(inventoryLink).ToBeVisibleAsync();
        await inventoryLink.FocusAsync();
        await Expect(inventoryLink).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync("Enter");

        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Panel de Inventario" }))
            .ToBeVisibleAsync(new() { Timeout = Timeout });
    }

    [Fact]
    public async Task EnterOnFocusedCartIncreaseButton_IncrementsQuantity()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();
        await ScanBurstForProductAsync(MilkBarcode, MilkName);

        var cartItem = Page.Locator("#pos-cart li").Filter(new() { HasText = MilkName });
        var quantityInput = cartItem.Locator("input[type='number']:visible");
        var quantityBefore = int.Parse(await quantityInput.InputValueAsync());

        var increaseButton = cartItem.Locator("button[aria-label='Aumentar cantidad']:visible");
        await increaseButton.FocusAsync();
        await Expect(increaseButton).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync("Enter");

        await Expect(quantityInput)
            .ToHaveValueAsync((quantityBefore + 1).ToString(), new() { Timeout = Timeout });
    }

    [Fact]
    public async Task EnterOnFocusedManagerAddProductButton_OpensProductPicker()
    {
        await ConfigureApiBaseUrlAsync();
        await HardLoadAuthenticatedPageAsync("/inventory/products");

        var addProductButton = Page.GetByRole(AriaRole.Button, new() { Name = "Agregar Producto" });
        await Expect(addProductButton).ToBeVisibleAsync(new() { Timeout = Timeout });
        await addProductButton.FocusAsync();
        await Expect(addProductButton).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync("Enter");

        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Catálogo Global de Productos" }))
            .ToBeVisibleAsync(new() { Timeout = Timeout });
    }

    // A scanner burst must stay a scan even when a button happens to hold focus: Enter
    // commits the buffered barcode and is swallowed so the focused control is NOT
    // activated. Without this, a naive "never preventDefault Enter" fix would click the
    // focused control on every scan.
    [Fact]
    public async Task ScanBurst_WithButtonFocused_CommitsScanWithoutActivatingTheButton()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();
        await ScanBurstForProductAsync(MilkBarcode, MilkName);

        var milkItem = Page.Locator("#pos-cart li").Filter(new() { HasText = MilkName });
        var milkQuantity = milkItem.Locator("input[type='number']:visible");
        var milkQuantityBefore = int.Parse(await milkQuantity.InputValueAsync());

        var increaseButton = milkItem.Locator("button[aria-label='Aumentar cantidad']:visible");
        await increaseButton.FocusAsync();
        await Expect(increaseButton).ToBeFocusedAsync(new() { Timeout = Timeout });

        await ScanBurstForProductAsync(SkimmedMilkBarcode, SkimmedMilkName);

        // The burst committed: the second product reached the cart.
        await Expect(Page.Locator("#pos-cart li").Filter(new() { HasText = SkimmedMilkName }))
            .ToBeVisibleAsync(new() { Timeout = Timeout });

        // The burst did not activate the focused button: the first line kept its quantity.
        await Expect(milkQuantity)
            .ToHaveValueAsync(milkQuantityBefore.ToString(), new() { Timeout = Timeout });
    }

    // ---- Manager click-alike containers (bug-manager-mouse-only-interactive-elements)
    // The sales-history rows/cards and the inventory price/stock cells were
    // mouse-only (@onclick with no tabindex, no key handling). They are focusable
    // containers now (tabindex="0"; the mobile card also role="button") that
    // activate on Enter/Space like a real button. bUnit pins the DOM contract;
    // these tests drive the real keyboard end-to-end because that is the surface
    // the bug lived on (browser activation semantics, focus order, visible ring).

    [Fact]
    public async Task EnterOnFocusedSalesHistoryRow_OpensSaleDetailModal()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();
        await EnsureAtLeastOneSaleViaApiAsync();

        await HardLoadAuthenticatedPageAsync("/inventory/sales-history");

        var row = Page.Locator("table tbody tr").First;
        // Fail fast on the page's honest error states instead of burning the full
        // timeout when the sales list cannot load (CI runs 38087962180/38090532182:
        // the load failed on a date-query 400 and both tests waited 300 s on rows
        // that could never render).
        await ExpectVisibleOrFailFastOnErrorStateAsync(
            row, "sales-history-load-error", "sales-history-load-failed");
        await row.FocusAsync();
        await Expect(row).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync("Enter");

        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Detalle de Venta" }))
            .ToBeVisibleAsync(new() { Timeout = Timeout });
    }

    [Fact]
    public async Task EnterOnFocusedSalesHistoryMobileCard_OpensSaleDetailModal()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();
        await EnsureAtLeastOneSaleViaApiAsync();

        // Below the lg breakpoint the table is hidden and the card list renders;
        // the card is the page's only explicit role="button".
        await Page.SetViewportSizeAsync(390, 844);
        await HardLoadAuthenticatedPageAsync("/inventory/sales-history");

        var card = Page.Locator("[role='button']").First;
        // Same fail-fast contract as the desktop row test above.
        await ExpectVisibleOrFailFastOnErrorStateAsync(
            card, "sales-history-load-error", "sales-history-load-failed");
        await card.FocusAsync();
        await Expect(card).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync("Enter");

        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Detalle de Venta" }))
            .ToBeVisibleAsync(new() { Timeout = Timeout });
    }

    [Fact]
    public async Task EnterOnFocusedInventoryPriceCell_OpensPriceModal()
    {
        await ConfigureApiBaseUrlAsync();
        await HardLoadAuthenticatedPageAsync("/inventory/products");

        var priceCell = Page.Locator("table tbody tr").First.Locator("td").Nth(2);
        await Expect(priceCell).ToBeVisibleAsync(new() { Timeout = Timeout });
        await priceCell.FocusAsync();
        await Expect(priceCell).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync("Enter");

        await Expect(Page.GetByRole(AriaRole.Heading, new() { NameRegex = new Regex("^Editar Precio") }))
            .ToBeVisibleAsync(new() { Timeout = Timeout });
    }

    [Fact]
    public async Task SpaceOnFocusedInventoryStockCell_OpensStockModal()
    {
        await ConfigureApiBaseUrlAsync();
        await HardLoadAuthenticatedPageAsync("/inventory/products");

        var stockCell = Page.Locator("table tbody tr").First.Locator("td").Nth(3);
        await Expect(stockCell).ToBeVisibleAsync(new() { Timeout = Timeout });
        await stockCell.FocusAsync();
        await Expect(stockCell).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync(" ");

        await Expect(Page.GetByRole(AriaRole.Heading, new() { NameRegex = new Regex("^Editar Stock") }))
            .ToBeVisibleAsync(new() { Timeout = Timeout });
    }

    // ---- Manager click-alike containers (task-orders-rows-keyboard) --------
    // The orders rows/cards carried the same mouse-only pattern as the
    // sales-history surfaces above: @onclick with no tabindex and no key
    // handling. They are focusable containers now (tabindex="0"; the mobile
    // card also role="button") that activate on Enter/Space like a real button.
    // These tests drive the real keyboard end-to-end — the surface the bug
    // lived on (browser activation semantics, focus order, visible ring) — and
    // double as the smoke for the change.

    [Fact]
    public async Task EnterOnFocusedOrdersRow_OpensOrderDetailModal()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();
        await EnsureAtLeastOneOrderViaApiAsync();

        await HardLoadAuthenticatedPageAsync("/inventory/orders");

        var row = Page.Locator("table[data-testid='orders-table-desktop'] tbody tr").First;
        // Same fail-fast contract as the sales-history pair: an orders-load failure
        // renders "orders-load-error"/"orders-load-failed" instead of rows.
        await ExpectVisibleOrFailFastOnErrorStateAsync(
            row, "orders-load-error", "orders-load-failed");
        await row.FocusAsync();
        await Expect(row).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync("Enter");

        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Detalles del Pedido" }))
            .ToBeVisibleAsync(new() { Timeout = Timeout });
    }

    [Fact]
    public async Task EnterOnFocusedOrdersMobileCard_OpensOrderDetailModal()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();
        await EnsureAtLeastOneOrderViaApiAsync();

        // Below the lg breakpoint the table is hidden and the card list renders;
        // the cards carry unique data-testids.
        await Page.SetViewportSizeAsync(390, 844);
        await HardLoadAuthenticatedPageAsync("/inventory/orders");

        var card = Page.Locator("[data-testid^='order-card-']").First;
        // Same fail-fast contract as the sales-history pair: an orders-load failure
        // renders "orders-load-error"/"orders-load-failed" instead of cards.
        await ExpectVisibleOrFailFastOnErrorStateAsync(
            card, "orders-load-error", "orders-load-failed");
        await card.FocusAsync();
        await Expect(card).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync("Enter");

        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Detalles del Pedido" }))
            .ToBeVisibleAsync(new() { Timeout = Timeout });
    }

    // The seeder creates no storefront orders (a fresh database renders the empty
    // copy), so the row/card tests seed one through the anonymous storefront API:
    // upsert a cart with a seeded product, then convert it into an order. The
    // store subdomain "principal" and product 7891234567890 are seeder fixtures.
    private async Task EnsureAtLeastOneOrderViaApiAsync()
    {
        var accessToken = await LoginForAccessTokenAsync();

        using var products = new HttpRequestMessage(
            HttpMethod.Get, "/api/products?search=7891234567890&page=1&pageSize=1");
        products.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var productsResponse = await Fixture.ApiClient.SendAsync(products);
        if (!productsResponse.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"GET /api/products failed with {(int)productsResponse.StatusCode}.");
        }

        var page = await productsResponse.Content.ReadFromJsonAsync<ProductsPage>(JsonWeb);
        var product = page?.Items.FirstOrDefault()
            ?? throw new InvalidOperationException("Seeded product 7891234567890 not found via GET /api/products.");

        const string Subdomain = "principal";

        using var cart = new HttpRequestMessage(
            HttpMethod.Post, $"/api/storefront/carts?subdomain={Subdomain}")
        {
            Content = JsonContent.Create(new
            {
                cartId = (Guid?)null,
                items = new[] { new { productId = product.Id, quantity = 1m } },
            }, options: JsonWeb),
        };
        using var cartResponse = await Fixture.ApiClient.SendAsync(cart);
        if (!cartResponse.IsSuccessStatusCode)
        {
            var body = await cartResponse.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"POST /api/storefront/carts failed with {(int)cartResponse.StatusCode}: {body}");
        }
        var createdCart = await cartResponse.Content.ReadFromJsonAsync<CartRef>(JsonWeb)
            ?? throw new InvalidOperationException("POST /api/storefront/carts returned no cart.");

        using var order = new HttpRequestMessage(
            HttpMethod.Post, $"/api/storefront/orders?subdomain={Subdomain}")
        {
            Content = JsonContent.Create(new
            {
                cartId = createdCart.Id,
                customerName = "Cliente E2E",
                customerEmail = "e2e-orders@example.com",
                fulfillmentMethod = "Pickup",
            }, options: JsonWeb),
        };
        using var orderResponse = await Fixture.ApiClient.SendAsync(order);
        if (!orderResponse.IsSuccessStatusCode)
        {
            var body = await orderResponse.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"POST /api/storefront/orders failed with {(int)orderResponse.StatusCode}: {body}");
        }
    }

    // The seeder creates no sales (a fresh database renders the empty copy), so the
    // row/card tests seed one through the API: the cheapest stable path to a rendered
    // row. The Guid ExternalId keeps an accidental retry from colliding.
    private async Task EnsureAtLeastOneSaleViaApiAsync()
    {
        var accessToken = await LoginForAccessTokenAsync();

        using var products = new HttpRequestMessage(
            HttpMethod.Get, "/api/products?search=7891234567890&page=1&pageSize=1");
        products.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var productsResponse = await Fixture.ApiClient.SendAsync(products);
        if (!productsResponse.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"GET /api/products failed with {(int)productsResponse.StatusCode}.");
        }

        var page = await productsResponse.Content.ReadFromJsonAsync<ProductsPage>(JsonWeb);
        var product = page?.Items.FirstOrDefault()
            ?? throw new InvalidOperationException("Seeded product 7891234567890 not found via GET /api/products.");

        using var sale = new HttpRequestMessage(HttpMethod.Post, "/api/sales")
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", accessToken) },
            Content = JsonContent.Create(new
            {
                externalId = Guid.NewGuid(),
                items = new[] { new { productId = product.Id, quantity = 1m } },
                cashTendered = 5000m, // seeded "Leche entera 1L" costs $1.290 ARS (+21% IVA)
                paymentMethod = "Cash",
            }, options: JsonWeb),
        };
        using var saleResponse = await Fixture.ApiClient.SendAsync(sale);
        if (!saleResponse.IsSuccessStatusCode)
        {
            var body = await saleResponse.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"POST /api/sales failed with {(int)saleResponse.StatusCode}: {body}");
        }
    }

    // POST /api/sales needs a Bearer token; log in via the API (same rate-limit
    // workaround as PlaywrightPageTestBase — loopback is a trusted proxy, so a
    // per-call X-Forwarded-For gets its own partition).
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
                var retryAfter = response.Headers.RetryAfter?.Delta
                    ?? (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow)
                    ?? TimeSpan.FromSeconds(15);
                await Task.Delay(retryAfter);
                continue;
            }

            var body = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"API login failed with {(int)response.StatusCode} ({response.StatusCode}): {body}");
        }
    }

    private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

    private sealed record ProductsPage(List<ProductRef> Items);

    private sealed record ProductRef(Guid Id, string Name, decimal Price);

    private sealed record CartRef(Guid Id);

    private sealed record LoginResponseDto(string AccessToken, string RefreshToken);

    // Types a barcode burst (rapid keystrokes flushed by Enter) until the product
    // shows up in the cart. The 500 ms settle mirrors the mouse-era barcode test: the
    // module attaches its window keydown listener after the POS layout's first render.
    private async Task ScanBurstForProductAsync(string barcode, string productName)
    {
        var cartItem = Page.Locator("#pos-cart li").Filter(new() { HasText = productName });

        for (var attempt = 1; attempt <= BurstAttempts; attempt++)
        {
            await Page.WaitForTimeoutAsync(500);
            await Page.Keyboard.TypeAsync(barcode);
            await Page.Keyboard.PressAsync("Enter");

            var timeout = attempt < BurstAttempts ? BurstAttemptTimeoutMs : Timeout;
            try
            {
                await Expect(cartItem).ToBeVisibleAsync(new() { Timeout = timeout });
                return;
            }
            catch (PlaywrightException) when (attempt < BurstAttempts)
            {
                // Burst cadence missed (split/stalled keys) — retry with a fresh burst.
            }
        }
    }
}
