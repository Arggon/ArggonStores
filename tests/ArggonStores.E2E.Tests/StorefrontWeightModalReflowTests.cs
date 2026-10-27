using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// Regression coverage for #921: at 360px with 200% text the storefront weight modal's
// subtotal and Cancelar/Confirmar footer overflowed their boxes. The footer must wrap
// (subtotal on its own line, buttons stacked with Confirmar on top), stay inside the
// panel without horizontal scroll, and keep 44px touch targets. 200% text is simulated
// by doubling the root font size, as in the other reflow tests.
[Trait("Category", "E2E")]
public sealed class StorefrontWeightModalReflowTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    [Fact]
    public async Task WeightModalFooter_At360With200PercentText_WrapsWithoutOverflow()
    {
        await Page.SetViewportSizeAsync(360, 900);
        await ConfigureApiBaseUrlAsync();
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/storefront/principal");
        await WaitForBlazorInteractiveAsync();

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        await Expect(Page.Locator("[data-testid^=storefront-add-]").First).ToBeVisibleAsync(new() { Timeout = timeout });

        // "Bananas" is a seeded weight product (DataSeeder.NewWeight); its add button opens the weight modal.
        var clicked = await Page.EvaluateAsync<bool>(
            "() => { const t = [...document.querySelectorAll('h1,h2,h3,h4,p,span,a')].find(e => e.textContent.trim() === 'Bananas');" +
            " for (let e = t; e; e = e.parentElement) { const b = e.querySelector('[data-testid^=storefront-add-]'); if (b) { b.click(); return true; } } return false; }");
        Assert.True(clicked, "Seeded weight product 'Bananas' was not found on the first storefront page.");

        var modal = Page.Locator("[data-testid=storefront-weight-modal]");
        await Expect(modal).ToBeVisibleAsync(new() { Timeout = timeout });

        await Page.AddStyleTagAsync(new() { Content = "html{font-size:200% !important}" });
        await Page.EvaluateAsync("async () => { await Promise.all(document.getAnimations().map(a => a.finished.catch(() => {}))); await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r))); }");

        var m = await modal.EvaluateAsync<double[]>(
            "w => { const R = e => e.getBoundingClientRect(); const panel = R(w.parentElement);" +
            " const sub = w.querySelector('[data-testid=storefront-weight-modal-subtotal]'); const row = sub.parentElement; const label = row.firstElementChild;" +
            " const [cancel, confirm] = w.querySelectorAll('[data-testid=storefront-weight-modal-actions] > button');" +
            " const out = [sub, row, cancel, confirm].some(e => { const r = R(e); return r.right > panel.right + 0.5 || r.left < panel.left - 0.5 || e.scrollWidth > e.clientWidth + 1; });" +
            " const cr = R(confirm), kr = R(cancel);" +
            " return [out ? 1 : 0, R(sub).top >= R(label).bottom - 1 ? 1 : 0, cr.bottom <= kr.top + 0.5 ? 1 : 0," +
            " Math.min(cr.height, kr.height), document.documentElement.scrollWidth > innerWidth ? 1 : 0]; }");

        Assert.True(m[0] == 0, "The subtotal or a footer button overflows or goes past the modal edge at 360px with 200% text.");
        Assert.True(m[1] == 1, "The subtotal amount did not move to its own line at 360px with 200% text.");
        Assert.True(m[2] == 1, "The footer buttons did not stack with Confirmar above Cancelar at 360px with 200% text.");
        Assert.True(m[3] >= 44, $"A footer button shrank to {m[3]}px, below the 44px touch target.");
        Assert.True(m[4] == 0, "The page scrolls horizontally at 360px with 200% text.");
    }
}
