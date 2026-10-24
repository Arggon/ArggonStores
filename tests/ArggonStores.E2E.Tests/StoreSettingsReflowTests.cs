using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// Regression coverage for #751 / #717 (bug-store-settings-200-percent-font-sidebar):
// at a 360px phone viewport with 200% text, Store settings must reflow without a
// horizontal page scroll (WCAG 1.4.10) and the Mercado Pago and Guardar button
// labels must not be clipped. 200% text is simulated by doubling the root font
// size, which scales every rem-based Tailwind size the way browser text zoom does.
[Trait("Category", "E2E")]
public sealed class StoreSettingsReflowTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private static readonly string[] LabelTestIds =
    [
        "mp-btn-oauth-label",
        "mp-btn-manual-label",
        "store-settings-save",
    ];

    [Fact]
    public async Task StoreSettings_At360With200PercentText_NoHorizontalOverflowAndLabelsNotClipped()
    {
        await Page.SetViewportSizeAsync(360, 800);
        await ConfigureApiBaseUrlAsync();
        await HardLoadAuthenticatedPageAsync("/inventory/store-settings");

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var save = Page.Locator("[data-testid=store-settings-save]");
        await Expect(save).ToBeVisibleAsync(new() { Timeout = timeout });

        await Page.AddStyleTagAsync(new() { Content = "html{font-size:200% !important}" });
        // Let layout settle after the root font-size change.
        await Page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");

        var overflow = await Page.EvaluateAsync<int>(
            "() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 0, $"Store settings scrolls sideways by {overflow}px at 360px with 200% text.");

        foreach (var testId in LabelTestIds)
        {
            var el = Page.Locator($"[data-testid={testId}]");
            await Expect(el).ToBeVisibleAsync(new() { Timeout = timeout });

            // The label (or, for Guardar, its first non-icon text run, which Button wraps in an inner span) must sit inside its button and the
            // viewport, and must not overflow its own box. The button's own scrollWidth is
            // not used: its ripple/spinner layers can exceed it without clipping the text.
            var clip = await el.EvaluateAsync<int[]>(
                "e => { const b = e.closest('button') ?? e; let r;" +
                " if (e === b) { const w = document.createTreeWalker(b, NodeFilter.SHOW_TEXT, { acceptNode: n => n.textContent.trim() && !n.parentElement.closest('.material-symbols-outlined') ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_SKIP });" +
                " const t = w.nextNode(); if (!t) return [999, 999, 999, 999]; const g = document.createRange(); g.selectNodeContents(t); r = g.getBoundingClientRect(); }" +
                " else r = e.getBoundingClientRect();" +
                " const br = b.getBoundingClientRect(); const vw = document.documentElement.clientWidth;" +
                " return [e === b ? 0 : e.scrollWidth - e.clientWidth, Math.round(r.right - br.right), Math.round(r.right - vw), Math.round(br.left - r.left)]; }");

            Assert.True(clip.All(v => v <= 1),
                $"'{testId}' is clipped at 360px with 200% text (overflow {clip[0]}px, past button {clip[1]}px, past viewport {clip[2]}px, before button {clip[3]}px).");
        }
    }
}
