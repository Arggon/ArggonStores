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

    // #920 / review L3: "12.345" in the storefront weight modal is the widest value
    // #920 reported. At 360px with 200% text it must fit inside the input (the
    // min-w-[calc(6ch+1rem)] floor covers the px-2 padding). Seeded "Bananas" is a
    // weight product, so its add button opens StorefrontWeightModal.
    [Fact]
    public async Task WeightModalStepper_At360With200PercentText_WidestWeightIsNotClipped()
    {
        await Page.SetViewportSizeAsync(360, 800);
        await ConfigureApiBaseUrlAsync();
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/storefront/principal");
        await WaitForBlazorInteractiveAsync();

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var card = Page.Locator("article, li, div").Filter(new() { HasText = "Bananas" })
            .Filter(new() { Has = Page.Locator("[data-testid^=storefront-add-]") }).Last;
        var add = card.Locator("[data-testid^=storefront-add-]").First;
        await Expect(add).ToBeVisibleAsync(new() { Timeout = timeout });
        await add.ClickAsync();

        var modal = Page.GetByTestId("storefront-weight-modal");
        var input = modal.Locator("input").First;
        await Expect(input).ToBeVisibleAsync(new() { Timeout = timeout });

        await Page.AddStyleTagAsync(new() { Content = "html{font-size:200% !important}" });
        await Page.EvaluateAsync("async () => { await Promise.all(document.getAnimations().map(a => a.finished.catch(() => {}))); await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r))); }");

        // Set the value without committing it (no change/blur) and measure.
        var m = await input.EvaluateAsync<double[]>(
            "i => { i.value = '12.345'; const st = i.parentElement.parentElement; const [minus, plus] = st.querySelectorAll(':scope > button');" +
            " const pr = plus.getBoundingClientRect(), mr = minus.getBoundingClientRect(), sr = st.getBoundingClientRect();" +
            " return [i.scrollWidth, i.clientWidth, Math.min(pr.width, pr.height, mr.width, mr.height), pr.right > sr.right + 0.5 ? 1 : 0]; }");

        Assert.True(m[0] <= m[1], $"The weight modal value '12.345' is clipped at 360px with 200% text (scrollWidth {m[0]} > clientWidth {m[1]}).");
        Assert.True(m[2] >= 44, $"A stepper button shrank to {m[2]}px, below the 44px touch target.");
        Assert.True(m[3] == 0, "The + button spills out of the stepper at 360px with 200% text.");
    }

    // #930 QA: at 100% text the stepper must keep dev's one-row layout — the value
    // between −/+ with the unit inline in the 240px stepper (360px), and the value
    // still between −/+ in the 182px cart-line stepper at 1366px (under the old
    // 12rem breakpoint it moved above the buttons).
    [Theory]
    [InlineData(360, true)]
    [InlineData(1366, false)]
    public async Task CartLineStepper_At100PercentText_StaysOneRow(int width, bool unitInline)
    {
        await Page.SetViewportSizeAsync(width, 900);
        await ConfigureApiBaseUrlAsync();
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/storefront/principal");
        await WaitForBlazorInteractiveAsync();

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var add = Page.Locator("[data-testid^=storefront-add-]").First;
        await Expect(add).ToBeVisibleAsync(new() { Timeout = timeout });
        await add.ClickAsync();

        var input = Page.Locator("input[id^=cart-qty-]").First;
        await Expect(input).ToBeVisibleAsync(new() { Timeout = timeout });
        await Page.EvaluateAsync("async () => { await Promise.all(document.getAnimations().map(a => a.finished.catch(() => {}))); await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r))); }");

        var m = await input.EvaluateAsync<double[]>(
            "i => { i.value = '999'; const st = i.parentElement.parentElement; const [minus, plus] = st.querySelectorAll(':scope > button');" +
            " const ir = i.getBoundingClientRect(), mr = minus.getBoundingClientRect(), pr = plus.getBoundingClientRect(), sr = st.getBoundingClientRect();" +
            " const mid = r => (r.top + r.bottom) / 2; const u = i.parentElement.querySelector('span');" +
            " const uin = u ? (Math.abs(mid(u.getBoundingClientRect()) - mid(ir)) < 4 ? 1 : 0) : 1;" +
            " return [ir.top < mr.bottom && ir.bottom > mr.top && ir.left >= mr.right - 0.5 && ir.right <= pr.left + 0.5 ? 1 : 0, uin, Math.min(pr.width, pr.height, mr.width, mr.height), sr.width]; }");

        Assert.True(m[0] == 1, $"At {width}px with 100% text the value left the row between − and + (stepper {m[3]}px wide).");
        if (unitInline)
        {
            Assert.True(m[1] == 1, $"At {width}px with 100% text the unit label wrapped under the value (stepper {m[3]}px wide).");
        }
        Assert.True(m[2] >= 44, $"A stepper button shrank to {m[2]}px, below the 44px touch target.");
    }
}
