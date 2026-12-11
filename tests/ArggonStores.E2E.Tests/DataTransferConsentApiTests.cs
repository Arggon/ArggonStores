using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class DataTransferConsentApiTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string StoreSubdomain = "principal";

    [Fact]
    public async Task Features_PublishTheConsent_AndAnOrderNeedsItsVersion()
    {
        using var features = await SendAsync(HttpMethod.Get, "/api/config/features");
        features.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await features.Content.ReadAsStreamAsync());
        var consent = document.RootElement.GetProperty("internationalTransferConsent");
        Assert.True(
            consent.GetProperty("enabled").GetBoolean(),
            "The E2E run must keep Privacy:InternationalTransfer enabled so that it exercises the real consent flow.");
        var provider = consent.GetProperty("provider").GetString();
        var country = consent.GetProperty("country").GetString();
        var textVersion = consent.GetProperty("textVersion").GetString();
        Assert.Equal(
            $"Consiento expresamente que mis datos personales se transfieran a {provider}, que aloja ArggonStores en {country}, "
            + "para que el servicio pueda funcionar (Ley 25.326, art. 12). Podés leer más en la Política de privacidad.",
            consent.GetProperty("text").GetString());

        var cartId = await CreateCartAsync();

        using var missing = await PostOrderAsync(cartId, dataTransferConsentVersion: null);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("DataTransferConsent.Missing", await ReadCodeAsync(missing));

        using var outdated = await PostOrderAsync(cartId, textVersion + "-old");
        Assert.Equal(HttpStatusCode.BadRequest, outdated.StatusCode);
        Assert.Equal("DataTransferConsent.Outdated", await ReadCodeAsync(outdated));

        using var accepted = await PostOrderAsync(cartId, textVersion);
        Assert.True(
            accepted.IsSuccessStatusCode,
            $"POST /api/storefront/orders with the current version failed: {(int)accepted.StatusCode} {await accepted.Content.ReadAsStringAsync()}");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Add("X-Forwarded-For", RateLimitPartitionIp);
        return await Fixture.ApiClient.SendAsync(request);
    }

    private async Task<Guid> CreateCartAsync()
    {
        using var products = await SendAsync(HttpMethod.Get, $"/api/storefront/products?subdomain={StoreSubdomain}&pageSize=1");
        products.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await products.Content.ReadAsStreamAsync());
        var productId = document.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid();

        using var cart = await SendAsync(
            HttpMethod.Post,
            $"/api/storefront/carts?subdomain={StoreSubdomain}",
            JsonContent.Create(new { items = new[] { new { productId, quantity = 1 } } }));
        var body = await cart.Content.ReadAsStringAsync();
        Assert.True(cart.IsSuccessStatusCode, $"POST /api/storefront/carts failed: {(int)cart.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid();
    }

    private Task<HttpResponseMessage> PostOrderAsync(Guid cartId, string? dataTransferConsentVersion) =>
        SendAsync(
            HttpMethod.Post,
            $"/api/storefront/orders?subdomain={StoreSubdomain}",
            JsonContent.Create(new
            {
                cartId,
                customerName = "Cliente E2E Consent",
                customerEmail = "e2e-consent@example.com",
                fulfillmentMethod = "Pickup",
                dataTransferConsentVersion
            }));

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
