using System.Text.Json;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

/// <summary>
/// bug-storefront-signed-in-orders-saved-as-guest: a storefront checkout submitted by a
/// signed-in customer must persist the order linked to that customer, so the order shows up
/// in /account/orders ("Mis pedidos"). The regression was client-side — the order POST went
/// out without the customer bearer and the API stored it as a guest order (CustomerId null) —
/// so only this end-to-end journey observes the actual fix.
/// </summary>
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

        // Fresh document load after registration: the customer session is restored from the
        // refresh cookie, exactly like the reported repro (sign in -> storefront checkout).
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
        // The address selector only renders for an authenticated customer session — it is the
        // in-page signal that the checkout is customer-linked before the order is submitted.
        await Expect(Page.GetByTestId("address-selector")).ToBeVisibleAsync(new() { Timeout = timeout });

        // Pickup keeps the flow free of shipping-address requirements.
        await Page.GetByTestId("checkout-fulfillment").SelectOptionAsync("Pickup");

        var orderPosted = Page.WaitForResponseAsync(
            r => r.Url.Contains("/api/storefront/orders") && r.Request.Method == "POST",
            new() { Timeout = timeout });
        await Page.GetByTestId("checkout-confirm").ClickAsync();
        var orderResponse = await orderPosted;
        // The response body travels with the failure: the API's global exception
        // handler answers unhandled 500s with {error, statusCode, traceId}, which is
        // the fastest path back to the server-side stack (CI 2026-10-10: a 500 from
        // the order creation racing a cart re-upsert, DbUpdateConcurrencyException
        // on the cart's xmin-guarded delete).
        Assert.True(orderResponse.Ok, $"POST /api/storefront/orders failed: {orderResponse.Status}: {await orderResponse.TextAsync()}");

        var orderId = await ReadOrderIdAsync(orderResponse);
        await Expect(Page.GetByText("Pedido creado")).ToBeVisibleAsync(new() { Timeout = timeout });

        // The reported symptom: the order was invisible in the account history.
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/account/orders");
        await WaitForBlazorInteractiveAsync();
        await Expect(Page.GetByTestId($"order-row-{orderId}"))
            .ToBeVisibleAsync(new() { Timeout = timeout });
    }

    [Fact]
    public async Task SignedInCustomer_OrderRow_OpensDetail_AndPayNowSurfacesServerOutcome()
    {
        // spec-customer-order-detail-pay-145: the "Mis pedidos" row opens the order
        // detail; a pending Card order offers "Pagar ahora", and pressing it runs the
        // real preference flow. The E2E host has no per-store MercadoPago credentials,
        // so the payment-preference endpoint fails closed — the page must surface that
        // outcome instead of navigating away or fabricating success.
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
        await Page.GetByTestId("checkout-confirm").ClickAsync();
        var orderResponse = await orderPosted;
        // Response body travels with the failure — see the sibling test's assert.
        Assert.True(orderResponse.Ok, $"POST /api/storefront/orders failed: {orderResponse.Status}: {await orderResponse.TextAsync()}");
        var orderId = await ReadOrderIdAsync(orderResponse);

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/account/orders");
        await WaitForBlazorInteractiveAsync();

        // The row is a link to the detail page (AppRoutes values carry no leading slash).
        var row = Page.GetByTestId($"order-row-{orderId}");
        await Expect(row).ToBeVisibleAsync(new() { Timeout = timeout });
        Assert.Equal($"account/orders/{orderId}", await row.GetAttributeAsync("href"));

        await row.ClickAsync();
        await Expect(Page.GetByTestId("order-detail-page")).ToBeVisibleAsync(new() { Timeout = timeout });
        await Expect(Page.GetByTestId("order-detail-status")).ToContainTextAsync("Pendiente de pago", new() { Timeout = timeout });
        await Expect(Page.GetByTestId("order-detail-total")).ToBeVisibleAsync(new() { Timeout = timeout });

        // Pending + Card → the pay affordance is offered. The failure path under the
        // click must be hermetic (bug: the first version assumed the host had no
        // MercadoPago credentials — true on CI, false on dev machines whose AppHost
        // user-secrets configure the gateway, where the preference succeeds and the
        // browser really navigates to the sandbox). So arm a transport abort on the
        // preference endpoint: the page must surface the failure inline and never
        // navigate away — the UX contract the detail page owns.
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

        // Registration authenticates the shopper immediately and lands on the profile page.
        await Expect(Page.GetByTestId("account-profile-page")).ToBeVisibleAsync(new() { Timeout = timeout });
    }

    private static async Task<Guid> ReadOrderIdAsync(IResponse response)
    {
        var parsed = JsonSerializer.Deserialize<OrderResponse>(await response.TextAsync(), JsonSerializerOptions.Web);
        Assert.NotNull(parsed);
        return parsed.Id;
    }

    private sealed record OrderResponse(Guid Id);
}
