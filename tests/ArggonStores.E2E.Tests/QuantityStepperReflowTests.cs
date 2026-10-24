using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// Regression coverage for #715: at 200% text the storefront cart line's
// QuantityStepper painted its unit label ("und") over the + button. The label must
// sit clear of both buttons, which must keep 44px touch targets. 200% text is
// simulated by doubling the root font size, as in the other reflow tests.
[Trait("Category", "E2E")]
public sealed class QuantityStepperReflowTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    [Fact]
    public async Task CartLineStepper_At1280With200PercentText_UnitLabelDoesNotOverlapButtons()
    {
        await Page.SetViewportSizeAsync(1280, 900);
        await ConfigureApiBaseUrlAsync();
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/storefront/principal");
        await WaitForBlazorInteractiveAsync();

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var add = Page.Locator("[data-testid^=storefront-add-]").First;
        await Expect(add).ToBeVisibleAsync(new() { Timeout = timeout });
        await add.ClickAsync();

        var input = Page.Locator("input[id^=cart-qty-]").First;
        await Expect(input).ToBeVisibleAsync(new() { Timeout = timeout });

        await Page.AddStyleTagAsync(new() { Content = "html{font-size:200% !important}" });
        // Wait for layout and any running animations (drawer slide, input spring) to settle before measuring.
        await Page.EvaluateAsync("async () => { await Promise.all(document.getAnimations().map(a => a.finished.catch(() => {}))); await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r))); }");

        var m = await input.EvaluateAsync<double[]>(
            "i => { const st = i.parentElement.parentElement; const [minus, plus] = st.querySelectorAll(':scope > button');" +
            " const u = i.parentElement.querySelector('span'); if (!u) return [999, 999, 0, 0];" +
            " const range = document.createRange(); range.selectNodeContents(u); const ur = range.getBoundingClientRect();" +
            " const pr = plus.getBoundingClientRect(), mr = minus.getBoundingClientRect();" +
            " const hits = r => ur.left < r.right - 0.5 && ur.right > r.left + 0.5 && ur.top < r.bottom - 0.5 && ur.bottom > r.top + 0.5;" +
            " return [hits(pr) ? 1 : 0, hits(mr) ? 1 : 0, Math.min(pr.width, pr.height, mr.width, mr.height), 0]; }");

        Assert.True(m[0] == 0, "The stepper's unit label overlaps the + button at 1280px with 200% text.");
        Assert.True(m[1] == 0, "The stepper's unit label overlaps the - button at 1280px with 200% text.");
        Assert.True(m[2] >= 44, $"A stepper button shrank to {m[2]}px, below the 44px touch target.");
    }

    // #920: at 360px with 200% text the value was clipped inside the input. The
    // input's scrollWidth must fit its clientWidth for a 3-digit quantity.
    [Fact]
    public async Task CartLineStepper_At360With200PercentText_ValueIsNotClipped()
    {
        await Page.SetViewportSizeAsync(360, 800);
        await ConfigureApiBaseUrlAsync();
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/storefront/principal");
        await WaitForBlazorInteractiveAsync();

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var add = Page.Locator("[data-testid^=storefront-add-]").First;
        await Expect(add).ToBeVisibleAsync(new() { Timeout = timeout });
        await add.ClickAsync();

        var input = Page.Locator("input[id^=cart-qty-]").First;
        await Expect(input).ToBeVisibleAsync(new() { Timeout = timeout });

        await Page.AddStyleTagAsync(new() { Content = "html{font-size:200% !important}" });
        await Page.EvaluateAsync("async () => { await Promise.all(document.getAnimations().map(a => a.finished.catch(() => {}))); await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r))); }");

        // Measure a 3-digit value without committing it (no change/blur), so the
        // cart quantity is untouched.
        var m = await input.EvaluateAsync<double[]>(
            "i => { i.value = '999'; const st = i.parentElement.parentElement; const [minus, plus] = st.querySelectorAll(':scope > button');" +
            " const pr = plus.getBoundingClientRect(), mr = minus.getBoundingClientRect(), sr = st.getBoundingClientRect();" +
            " return [i.scrollWidth, i.clientWidth, Math.min(pr.width, pr.height, mr.width, mr.height), pr.right > sr.right + 0.5 ? 1 : 0]; }");

        Assert.True(m[0] <= m[1], $"The stepper value is clipped at 360px with 200% text (scrollWidth {m[0]} > clientWidth {m[1]}).");
        Assert.True(m[2] >= 44, $"A stepper button shrank to {m[2]}px, below the 44px touch target.");
        Assert.True(m[3] == 0, "The + button spills out of the stepper at 360px with 200% text.");
    }
}
