using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class PosOrderJourneyTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    [Fact]
    public async Task ScanBarcode_AddsProductToCart()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();
        await ScanBarcodeAsync("7891234567890");

        var cartItem = Page.Locator("#pos-cart li").Filter(new() { HasText = "Leche Entera 1L" });
        await Expect(cartItem).ToBeVisibleAsync();
    }

    [Fact]
    public async Task CashCheckout_CompletesSale()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();
        await ScanBarcodeAsync("7891234567890");

        await Page.ClickAsync("#pos-pay-now");

        var cashOption = Page.GetByRole(AriaRole.Button, new() { Name = "Efectivo" });
        await Expect(cashOption).ToBeVisibleAsync();
        await cashOption.ClickAsync();

        var cashInput = Page.Locator("input[placeholder='0.00'][type='text']");
        await Expect(cashInput).ToBeVisibleAsync();

        var totalText = (await Page.Locator("p", new() { HasText = "Monto a Pagar" })
            .Locator("xpath=following-sibling::p[1]")
            .InnerTextAsync()).Trim();
        var total = ParseMoney(totalText);

        await cashInput.FillAsync(total.ToString("0.00", CultureInfo.InvariantCulture));

        var completeButton = Page.GetByRole(AriaRole.Button, new() { Name = "Completar Venta" });
        await Expect(completeButton).ToBeEnabledAsync();

        // Register before the click: the receipt is a PDF rendered on a canvas, so capture the
        // created sale's id from the POST /api/sales response to cross-check persistence via API.
        var saleResponseTask = Page.WaitForResponseAsync(
            response => response.Request.Method == "POST" && response.Url.Contains("/api/sales"));

        await completeButton.ClickAsync();

        await Expect(Page.Locator("#pos-receipt")).ToBeVisibleAsync();

        var saleResponse = await saleResponseTask;
        Assert.NotNull(saleResponse);
        var createdBody = await saleResponse!.JsonAsync();
        Assert.NotNull(createdBody);
        var saleId = createdBody.Value.GetProperty("id").GetGuid();
        Assert.Equal(total, createdBody.Value.GetProperty("total").GetDecimal());

        // The sale must be persisted server-side: fetch it back through the API and assert it is
        // the specific order just completed (matched by its own id), not any prior persisted one.
        var accessToken = await LoginForAccessTokenAsync();
        using var persistedRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/sales/{saleId}");
        persistedRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var persistedResponse = await Fixture.ApiClient.SendAsync(persistedRequest);
        Assert.True(persistedResponse.IsSuccessStatusCode,
            $"GET /api/sales/{saleId} returned HTTP {(int)persistedResponse.StatusCode}");

        var persisted = await persistedResponse.Content.ReadFromJsonAsync<PersistedSaleDto>();
        Assert.NotNull(persisted);
        Assert.Equal(saleId, persisted.Id);
        Assert.Equal(total, persisted.Total);
        Assert.Equal("cash", persisted.PaymentMethod!, ignoreCase: true);
    }

    [Fact]
    public async Task CashCheckout_WithCustomerPickedByKeyboard_LinksSaleToCustomer()
    {
        // story-pos-customer-picker: Consumidor Final is preselected; the cashier
        // can search by DNI, pick with Enter, and the sale carries the customer.
        var accessToken = await LoginForAccessTokenAsync();
        var dni = $"30{Random.Shared.Next(100000, 999999)}";
        using var createCustomer = new HttpRequestMessage(HttpMethod.Post, "/api/customers")
        {
            Content = JsonContent.Create(new { fullName = "Cliente E2E", documentNumber = dni }),
        };
        createCustomer.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var created = await Fixture.ApiClient.SendAsync(createCustomer);
        Assert.True(created.IsSuccessStatusCode, $"POST /api/customers returned HTTP {(int)created.StatusCode}");
        var customerId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();
        await ScanBarcodeAsync("7891234567890");

        await Expect(Page.GetByTestId("pos-customer-current")).ToContainTextAsync("Consumidor Final");
        await Page.GetByTestId("pos-customer-change").ClickAsync();
        await Page.GetByTestId("pos-customer-search").PressSequentiallyAsync(dni);
        await Expect(Page.GetByTestId("pos-customer-option").Filter(new() { HasText = "Cliente E2E" })).ToBeVisibleAsync();
        await Page.GetByTestId("pos-customer-search").PressAsync("Enter");
        await Expect(Page.GetByTestId("pos-customer-current")).ToContainTextAsync("Cliente E2E");

        await Page.ClickAsync("#pos-pay-now");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Efectivo" }).ClickAsync();
        var cashInput = Page.Locator("input[placeholder='0.00'][type='text']");
        await Expect(cashInput).ToBeVisibleAsync();
        var total = ParseMoney((await Page.Locator("p", new() { HasText = "Monto a Pagar" })
            .Locator("xpath=following-sibling::p[1]").InnerTextAsync()).Trim());
        await cashInput.FillAsync(total.ToString("0.00", CultureInfo.InvariantCulture));

        var saleResponseTask = Page.WaitForResponseAsync(
            response => response.Request.Method == "POST" && response.Url.Contains("/api/sales"));
        await Page.GetByRole(AriaRole.Button, new() { Name = "Completar Venta" }).ClickAsync();
        await Expect(Page.Locator("#pos-receipt")).ToBeVisibleAsync();

        var body = await (await saleResponseTask).JsonAsync();
        Assert.Equal(customerId, body!.Value.GetProperty("customerId").GetGuid());
        Assert.Equal("Cliente E2E", body.Value.GetProperty("customerName").GetString());
    }

    private async Task ScanBarcodeAsync(string barcode)
    {
        // barcode.js only fires for keydowns outside editable fields, and the product-search
        // input autofocuses on navigation — blur it so the scan reaches the window listener.
        await Page.EvaluateAsync("document.activeElement?.blur()");

        // Give the barcode JS module a moment to attach its window keydown listener after
        // PosLayout's first render; otherwise the buffered keystrokes would be lost.
        await Page.WaitForTimeoutAsync(500);

        // barcode.js buffers rapid keystrokes (inter-key gap < 50ms) and flushes on Enter.
        await Page.Keyboard.TypeAsync(barcode);
        await Page.Keyboard.PressAsync("Enter");
    }

    // GET /api/sales/{id} requires a Bearer token; log in via the API (same rate-limit
    // workaround as PlaywrightPageTestBase — loopback is a trusted proxy, so a per-call
    // X-Forwarded-For gets its own partition).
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

    private static decimal ParseMoney(string text)
    {
        var digits = new string(text.Where(c => char.IsDigit(c) || c is '.' or ',').ToArray());
        var lastDot = digits.LastIndexOf('.');
        var lastComma = digits.LastIndexOf(',');
        var decimalSeparator = lastDot > lastComma ? '.' : ',';
        var normalized = decimalSeparator == ','
            ? digits.Replace(".", string.Empty).Replace(",", ".")
            : digits.Replace(",", string.Empty);
        return decimal.Parse(normalized, CultureInfo.InvariantCulture);
    }

    private sealed record LoginResponseDto(string AccessToken, string RefreshToken);

    private sealed record PersistedSaleDto(Guid Id, decimal Total, string? PaymentMethod);
}

