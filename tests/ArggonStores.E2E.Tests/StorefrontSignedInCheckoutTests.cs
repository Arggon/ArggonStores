using System.Text.Json;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class StorefrontSignedInCheckoutTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string StoreSubdomain = "principal";
    private const string CustomerPassword = "Passw0rd1!";

    [Fact]
    public async Task SignedInCustomer_Checkout_OrderAppearsInAccountOrders()
    {
        await ConfigureApiBaseUrlAsync();
        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var email = $"e2e-signed-in-{Guid.NewGuid():N}@example.com";

        await RegisterCustomerAsync(email, timeout);

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + $"/storefront/{StoreSubdomain}");
        await WaitForBlazorInteractiveAsync();

        var productCard = Page.Locator("article[data-testid^=\"storefront-product-\"]").First;
        await Expect(productCard).ToBeVisibleAsync(new() { Timeout = timeout });

        var testId = await productCard.GetAttributeAsync("data-testid");
        Assert.NotNull(testId);
        var productId = testId["storefront-product-".Length..];

        await Page.GetByTestId($"storefront-add-{productId}").ClickAsync();
        await Page.GetByTestId("checkout-open").ClickAsync();

        await Expect(Page.GetByTestId("checkout-form")).ToBeVisibleAsync(new() { Timeout = timeout });
        await Expect(Page.GetByTestId("address-selector")).ToBeVisibleAsync(new() { Timeout = timeout });

        await Page.GetByTestId("checkout-fulfillment").SelectOptionAsync("Pickup");

        var consent = Page.GetByTestId("data-transfer-consent");
        await Expect(consent).ToBeVisibleAsync(new() { Timeout = timeout });
        Assert.False(await consent.IsCheckedAsync(), "the data transfer consent must start unticked");
        await Page.GetByTestId("checkout-confirm").ClickAsync();
        await Expect(Page.GetByTestId("checkout-error"))
            .ToContainTextAsync("Tenés que consentir la transferencia", new() { Timeout = timeout });

        var orderPosted = Page.WaitForResponseAsync(
            r => r.Url.Contains("/api/storefront/orders") && r.Request.Method == "POST",
            new() { Timeout = timeout });
        await AcceptDataTransferConsentAsync();
        await Page.GetByTestId("checkout-confirm").ClickAsync();
        var orderResponse = await orderPosted;
        Assert.True(orderResponse.Ok, $"POST /api/storefront/orders failed: {orderResponse.Status}: {await orderResponse.TextAsync()}");
        var postedBody = orderResponse.Request.PostData;
        Assert.NotNull(postedBody);
        var posted = JsonSerializer.Deserialize<PostedOrder>(postedBody, JsonSerializerOptions.Web);
        Assert.Equal(await ReadDataTransferConsentVersionAsync(), posted?.DataTransferConsentVersion);

        var orderId = await ReadOrderIdAsync(orderResponse);
        await Expect(Page.GetByText("Pedido creado")).ToBeVisibleAsync(new() { Timeout = timeout });

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/account/orders");
        await WaitForBlazorInteractiveAsync();
        await Expect(Page.GetByTestId($"order-row-{orderId}"))
            .ToBeVisibleAsync(new() { Timeout = timeout });
    }

    [Fact]
    public async Task SignedInCustomer_OrderRow_OpensDetail_AndPayNowSurfacesServerOutcome()
    {
        await ConfigureApiBaseUrlAsync();
        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var email = $"e2e-order-detail-{Guid.NewGuid():N}@example.com";

        await RegisterCustomerAsync(email, timeout);

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + $"/storefront/{StoreSubdomain}");
        await WaitForBlazorInteractiveAsync();

        var productCard = Page.Locator("article[data-testid^=\"storefront-product-\"]").First;
        await Expect(productCard).ToBeVisibleAsync(new() { Timeout = timeout });
        var testId = await productCard.GetAttributeAsync("data-testid");
        Assert.NotNull(testId);
        var productId = testId["storefront-product-".Length..];

        await Page.GetByTestId($"storefront-add-{productId}").ClickAsync();
        await Page.GetByTestId("checkout-open").ClickAsync();
        await Expect(Page.GetByTestId("checkout-form")).ToBeVisibleAsync(new() { Timeout = timeout });
        await Page.GetByTestId("checkout-fulfillment").SelectOptionAsync("Pickup");

        var orderPosted = Page.WaitForResponseAsync(
            r => r.Url.Contains("/api/storefront/orders") && r.Request.Method == "POST",
            new() { Timeout = timeout });
        await AcceptDataTransferConsentAsync();
        await Page.GetByTestId("checkout-confirm").ClickAsync();
        var orderResponse = await orderPosted;
        Assert.True(orderResponse.Ok, $"POST /api/storefront/orders failed: {orderResponse.Status}: {await orderResponse.TextAsync()}");
        var orderId = await ReadOrderIdAsync(orderResponse);

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/account/orders");
        await WaitForBlazorInteractiveAsync();

        var row = Page.GetByTestId($"order-row-{orderId}");
        await Expect(row).ToBeVisibleAsync(new() { Timeout = timeout });
        Assert.Equal($"account/orders/{orderId}", await row.GetAttributeAsync("href"));

        await row.ClickAsync();
        await Expect(Page.GetByTestId("order-detail-page")).ToBeVisibleAsync(new() { Timeout = timeout });
        await Expect(Page.GetByTestId("order-detail-status")).ToContainTextAsync("Pendiente de pago", new() { Timeout = timeout });
        await Expect(Page.GetByTestId("order-detail-total")).ToBeVisibleAsync(new() { Timeout = timeout });

        await Expect(Page.GetByTestId("order-pay-now")).ToBeVisibleAsync(new() { Timeout = timeout });
        await ArmRouteAbortAsync("**/api/account/orders/*/payment-preference**");
        await Page.GetByTestId("order-pay-now").ClickAsync();

        await Expect(Page.GetByTestId("order-pay-error")).ToBeVisibleAsync(new() { Timeout = timeout });
        Assert.Contains($"/account/orders/{orderId}", Page.Url);
    }

    private async Task RegisterCustomerAsync(string email, float timeout)
    {
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/account/register");
        await WaitForBlazorInteractiveAsync();

        await Page.GetByTestId("account-register-name").FillAsync("E2E Shopper");
        await Page.GetByTestId("account-register-email").FillAsync(email);
        await Page.GetByTestId("account-register-password").FillAsync(CustomerPassword);
        await Page.GetByTestId("account-register-password-confirm").FillAsync(CustomerPassword);
        await Page.GetByTestId("account-register-submit").ClickAsync();
        await Expect(Page.GetByTestId("account-register-error"))
            .ToContainTextAsync("Tenés que consentir la transferencia", new() { Timeout = timeout });
        await Expect(Page.GetByTestId("account-profile-page")).ToHaveCountAsync(0);

        await AcceptDataTransferConsentAsync();
        await Page.GetByTestId("account-register-submit").ClickAsync();

        await Expect(Page.GetByTestId("account-profile-page")).ToBeVisibleAsync(new() { Timeout = timeout });
    }

    private static async Task<Guid> ReadOrderIdAsync(IResponse response)
    {
        var parsed = JsonSerializer.Deserialize<OrderResponse>(await response.TextAsync(), JsonSerializerOptions.Web);
        Assert.NotNull(parsed);
        return parsed.Id;
    }

    private sealed record OrderResponse(Guid Id);

    private sealed record PostedOrder(string? DataTransferConsentVersion);
}
