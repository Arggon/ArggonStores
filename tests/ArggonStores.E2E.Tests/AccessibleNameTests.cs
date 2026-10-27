using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// Regression coverage for bug-missing-accessible-names-and-labels: every control the
// axe triage flagged with select-name/label violations keeps an accessible name. Each
// scan is scoped to the affected region (Locator.RunAxe, same doctrine as
// StorefrontCheckoutAccessibilityTests) so unrelated page-shell findings cannot mask
// or fail the rules under test.
[Trait("Category", "E2E")]
public sealed class AccessibleNameTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    [Fact]
    public async Task LoginForm_InputsHaveAccessibleNames()
    {
        await ConfigureApiBaseUrlAsync();
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/login");
        await WaitForBlazorInteractiveAsync();

        var form = Page.Locator("form").First;
        await Expect(form.Locator("[data-testid=login-username]"))
            .ToBeVisibleAsync(new() { Timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds });

        var results = await form.RunAxe(RuleOptions("label"));

        AssertNoViolations(results, "label");
    }

    [Fact]
    public async Task PosCategoryFilter_HasAccessibleName()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        var region = Page.Locator("#pos-product-search-root");
        await Expect(region.Locator("select[aria-label='Filtrar por categoría']"))
            .ToBeVisibleAsync(new() { Timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds });

        var results = await region.RunAxe(RuleOptions("select-name"));

        AssertNoViolations(results, "select-name");
    }

    [Fact]
    public async Task InventoryCategoryFilter_HasAccessibleName()
    {
        await ConfigureApiBaseUrlAsync();
        // /inventory is the Dashboard; the Inventory page lives at /inventory/products.
        await HardLoadAuthenticatedPageAsync("/inventory/products");

        var select = Page.Locator("select[aria-label='Filtrar por categoría']");
        await Expect(select).ToBeVisibleAsync(new() { Timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds });

        var results = await select.RunAxe(RuleOptions("select-name"));

        AssertNoViolations(results, "select-name");
    }

    [Fact]
    public async Task SalesHistoryDateFilters_HaveAccessibleNames()
    {
        await ConfigureApiBaseUrlAsync();
        await HardLoadAuthenticatedPageAsync("/inventory/sales-history");

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var from = Page.Locator("#sales-history-from");
        var to = Page.Locator("#sales-history-to");
        await Expect(from).ToBeVisibleAsync(new() { Timeout = timeout });
        await Expect(to).ToBeVisibleAsync(new() { Timeout = timeout });

        AssertNoViolations(await from.RunAxe(RuleOptions("label")), "label");
        AssertNoViolations(await to.RunAxe(RuleOptions("label")), "label");
    }

    private static AxeRunOptions RuleOptions(string rule) => new()
    {
        RunOnly = new RunOnlyOptions { Type = "rule", Values = [rule] },
    };

    private static void AssertNoViolations(AxeResult results, string rule)
    {
        var offenders = results.Violations
            .Where(v => v.Id == rule)
            .ToArray();

        if (offenders.Length > 0)
        {
            var details = string.Join(
                Environment.NewLine,
                offenders.Select(v =>
                    $"{v.Id} [{v.Impact}] {v.Help} ({v.HelpUrl}){Environment.NewLine}" +
                    string.Join(Environment.NewLine, v.Nodes.Select(n => $"  {n.Html}"))));

            Assert.Fail($"{rule} accessibility violations:{Environment.NewLine}{details}");
        }
    }
}
