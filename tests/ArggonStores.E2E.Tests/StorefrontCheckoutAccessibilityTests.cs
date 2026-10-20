using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class StorefrontCheckoutAccessibilityTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string StoreSubdomain = "principal";

    // Regression coverage for openspec add-checkout-address-input-labels: the storefront
    // checkout address inputs must never regress to placeholder-only (axe rules "label"
    // and "form-field-multiple-labels"), and the fulfillment select must keep its
    // accessible name (rule "select-name", bug-missing-accessible-names-and-labels).
    // The scan is scoped to the checkout form region
    // (Locator.RunAxe) so unrelated page-shell findings (e.g. the storefront hero or
    // cart drawer) cannot mask or fail these rules; page-shell violations would be
    // follow-ups outside this change. The flow reaches checkout as a guest storefront
    // visitor (consistent with StorefrontJourneyTests); auth state does not alter the
    // form's accessible markup.
    [Fact]
    public async Task CheckoutForm_HasNoLabelViolations()
    {
        await ConfigureApiBaseUrlAsync();
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + $"/storefront/{StoreSubdomain}");
        await WaitForBlazorInteractiveAsync();

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;

        // Put an item in the cart so the checkout flow is in its reachable state
        // (the confirm button is disabled with an empty cart), then reach the checkout
        // form on the same page.
        var productCard = Page.Locator("article[data-testid^=\"storefront-product-\"]").First;
        await Expect(productCard).ToBeVisibleAsync(new() { Timeout = timeout });

        var testId = await productCard.GetAttributeAsync("data-testid");
        Assert.NotNull(testId);
        var productId = testId["storefront-product-".Length..];

        await Page.GetByTestId($"storefront-add-{productId}").ClickAsync();

        // The checkout form only renders after clicking the cart drawer's
        // "Finalizar Compra" trigger, located by its stable data-testid
        // (task-issue-62) instead of the fragile role/text selector.
        await Page.GetByTestId("checkout-open").ClickAsync();

        var checkoutForm = Page.GetByTestId("checkout-form");
        await Expect(checkoutForm.Locator("[data-testid=checkout-shipping-line2]"))
            .ToBeVisibleAsync(new() { Timeout = timeout });

        var options = new AxeRunOptions
        {
            RunOnly = new RunOnlyOptions
            {
                Type = "tag",
                Values = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"],
            },
        };

        var results = await checkoutForm.RunAxe(options);

        var offenders = results.Violations
            .Where(v => v.Id is "label" or "form-field-multiple-labels" or "select-name")
            .ToArray();

        if (offenders.Length > 0)
        {
            var details = string.Join(
                Environment.NewLine,
                offenders.Select(v =>
                    $"{v.Id} [{v.Impact}] {v.Help} ({v.HelpUrl}){Environment.NewLine}" +
                    string.Join(Environment.NewLine, v.Nodes.Select(n => $"  {n.Html}"))));

            Assert.Fail($"Checkout form has label accessibility violations:{Environment.NewLine}{details}");
        }
    }
}
