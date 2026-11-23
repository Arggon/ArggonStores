using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class StorefrontCheckoutAccessibilityTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string StoreSubdomain = "principal";











    [Fact]
    public async Task CheckoutForm_HasNoLabelViolations()
    {
        await ConfigureApiBaseUrlAsync();
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + $"/storefront/{StoreSubdomain}");
        await WaitForBlazorInteractiveAsync();

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;




        var productCard = Page.Locator("article[data-testid^=\"storefront-product-\"]").First;
        await Expect(productCard).ToBeVisibleAsync(new() { Timeout = timeout });

        var testId = await productCard.GetAttributeAsync("data-testid");
        Assert.NotNull(testId);
        var productId = testId["storefront-product-".Length..];

        await Page.GetByTestId($"storefront-add-{productId}").ClickAsync();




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
