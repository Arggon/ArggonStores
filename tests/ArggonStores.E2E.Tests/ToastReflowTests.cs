using System.Text.Json;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// Regression coverage for #825: a long error toast at 360/412px with 200% text grew
// taller than the viewport and its end could not be reached. The toast must stay
// inside the viewport, scroll inside itself, and keep its 44px close button in view.
// The save failure is forced by fulfilling the settings PUT with a 500 whose problem
// body carries ~330 characters of Spanish text (the QA repro on #802).
[Trait("Category", "E2E")]
public sealed class ToastReflowTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string LongDetail =
        "No se pudo guardar la configuración de la tienda porque el servidor de pagos devolvió un error inesperado " +
        "durante la verificación de las credenciales de Mercado Pago. Revisá que el token de acceso y la clave pública " +
        "correspondan a la misma cuenta, que la cuenta esté habilitada para cobrar y volvé a intentarlo en unos minutos " +
        "antes de contactar a soporte técnico.";

    [Theory]
    [InlineData(360)]
    [InlineData(412)]
    public async Task LongErrorToast_With200PercentText_FitsViewportScrollsAndKeepsCloseInView(int width)
    {
        await Page.SetViewportSizeAsync(width, 800);
        await ConfigureApiBaseUrlAsync();
        await HardLoadAuthenticatedPageAsync("/inventory/store-settings");

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var save = Page.Locator("[data-testid=store-settings-save]");
        await Expect(save).ToBeVisibleAsync(new() { Timeout = timeout });

        var problem = JsonSerializer.Serialize(new { title = LongDetail, detail = LongDetail, status = 500 });
        await Page.RouteAsync("**/api/stores/*/settings", route =>
            route.Request.Method == "PUT"
                ? route.FulfillAsync(new() { Status = 500, ContentType = "application/problem+json", Body = problem })
                : route.FallbackAsync());

        await Page.AddStyleTagAsync(new() { Content = "html{font-size:200% !important}" });
        await save.ClickAsync();

        var toast = Page.Locator(".toast-placement");
        await Expect(toast).ToBeVisibleAsync(new() { Timeout = timeout });
        // Measure the settled box: toast-rise-in translates it up to 100% of its height
        // during the 0.3s entrance, which made build 405 read it mid-flight (flaky).
        await toast.EvaluateAsync("t => Promise.all(t.getAnimations().map(a => a.finished.catch(() => null)))");
        await Page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");

        // [top, bottom, viewportHeight, scrollHeight, clientHeight]
        var box = await toast.EvaluateAsync<double[]>(
            "t => { const r = t.getBoundingClientRect(); return [r.top, r.bottom, window.innerHeight, t.scrollHeight, t.clientHeight]; }");
        Assert.True(box[0] >= 0 && box[1] <= box[2] + 0.5,
            $"Toast spans {box[0]:0}..{box[1]:0}px, outside the {box[2]:0}px viewport at {width}px with 200% text.");
        Assert.True(box[1] - box[0] < box[2], $"Toast covers the whole {box[2]:0}px viewport at {width}px.");

        if (box[3] > box[4] + 1)
        {
            // Overflowing content must be reachable by scrolling inside the toast.
            var reached = await toast.EvaluateAsync<bool>(
                "t => { t.scrollTop = t.scrollHeight; return Math.abs(t.scrollTop + t.clientHeight - t.scrollHeight) <= 1; }");
            Assert.True(reached, $"The end of the toast cannot be scrolled into view at {width}px.");
        }

        var close = toast.GetByRole(AriaRole.Button, new() { Name = "Cerrar", Exact = true });
        await Expect(close).ToBeInViewportAsync(new() { Ratio = 1, Timeout = timeout });
        var size = await close.EvaluateAsync<double[]>("b => { const r = b.getBoundingClientRect(); return [r.width, r.height]; }");
        Assert.True(size[0] >= 44 && size[1] >= 44, $"Toast close button is {size[0]:0}x{size[1]:0}, under 44x44.");

        await close.ClickAsync();
        await Expect(toast).ToHaveCountAsync(0, new() { Timeout = timeout });
    }

    // #874: after a failed save focus stays on Guardar (the error is announced via
    // role=alert); Tab reaches the toast's close button next, the message keeps
    // most of the toast width at 200% text, and Esc closes the toast and returns
    // focus to Guardar.
    [Theory]
    [InlineData(360)]
    [InlineData(412)]
    public async Task FailedSaveToast_TabReachesClose_EscClosesAndRestoresFocus(int width)
    {
        await Page.SetViewportSizeAsync(width, 800);
        await ConfigureApiBaseUrlAsync();
        await HardLoadAuthenticatedPageAsync("/inventory/store-settings");

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var save = Page.Locator("[data-testid=store-settings-save]");
        await Expect(save).ToBeVisibleAsync(new() { Timeout = timeout });

        var problem = JsonSerializer.Serialize(new { title = "No se pudo guardar.", detail = LongDetail, status = 500 });
        await Page.RouteAsync("**/api/stores/*/settings", route =>
            route.Request.Method == "PUT"
                ? route.FulfillAsync(new() { Status = 500, ContentType = "application/problem+json", Body = problem })
                : route.FallbackAsync());

        await Page.AddStyleTagAsync(new() { Content = "html{font-size:200% !important}" });
        await save.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");

        var toast = Page.Locator(".toast-placement[role=alert]");
        await Expect(toast).ToBeVisibleAsync(new() { Timeout = timeout });
        await toast.EvaluateAsync("t => Promise.all(t.getAnimations().map(a => a.finished.catch(() => null)))");
        await Page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
        await Expect(save).ToBeFocusedAsync(new() { Timeout = timeout });

        // [messageWidth, toastInnerWidth, closeWidth, closeHeight]
        var dims = await toast.EvaluateAsync<double[]>(
            "t => { const m = t.firstElementChild, c = t.querySelector('.toast-close'), cs = getComputedStyle(t);" +
            " const inner = t.clientWidth - parseFloat(cs.paddingLeft) - parseFloat(cs.paddingRight);" +
            " const cr = c.getBoundingClientRect(); return [m.getBoundingClientRect().width, inner, cr.width, cr.height]; }");
        Assert.True(dims[2] >= 44 && dims[2] < 50 && dims[3] >= 44 && dims[3] < 50,
            $"Close button is {dims[2]:0}x{dims[3]:0}; expected a 44px target, not a rem-scaled column.");
        Assert.True(dims[0] >= dims[1] * 0.6,
            $"Message is {dims[0]:0}px of {dims[1]:0}px toast width at {width}px with 200% text.");

        var close = toast.Locator(".toast-close");
        await Page.Keyboard.PressAsync("Tab");
        await Expect(close).ToBeFocusedAsync(new() { Timeout = timeout });
        await Page.Keyboard.PressAsync("Shift+Tab");
        await Expect(save).ToBeFocusedAsync(new() { Timeout = timeout });

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.Locator(".toast-placement")).ToHaveCountAsync(0, new() { Timeout = timeout });
        await Expect(save).ToBeFocusedAsync(new() { Timeout = timeout });
    }

    // Reviewer on #899: with a toast showing, Esc pressed in a non-modal popover
    // must reach the popover (no preventDefault/stopPropagation) and leave the
    // toast open; once the popover is gone, Esc closes the toast again.
    [Fact]
    public async Task OpenPopover_KeepsEsc_ToastStaysOpen()
    {
        await Page.SetViewportSizeAsync(1280, 800);
        await ConfigureApiBaseUrlAsync();
        await HardLoadAuthenticatedPageAsync("/inventory/store-settings");

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var save = Page.Locator("[data-testid=store-settings-save]");
        await Expect(save).ToBeVisibleAsync(new() { Timeout = timeout });

        var problem = JsonSerializer.Serialize(new { title = "No se pudo guardar.", detail = LongDetail, status = 500 });
        await Page.RouteAsync("**/api/stores/*/settings", route =>
            route.Request.Method == "PUT"
                ? route.FulfillAsync(new() { Status = 500, ContentType = "application/problem+json", Body = problem })
                : route.FallbackAsync());

        await save.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        var toast = Page.Locator(".toast-placement[role=alert]");
        await Expect(toast).ToBeVisibleAsync(new() { Timeout = timeout });

        // A non-modal popover with its own Esc handler, focus inside it.
        await Page.EvaluateAsync(@"() => {
            const p = document.createElement('div');
            p.id = 'esc-probe'; p.setAttribute('data-popover-open', '');
            p.innerHTML = '<button id=""esc-probe-btn"">x</button>';
            window.__escSeen = null;
            p.addEventListener('keydown', e => {
                if (e.key !== 'Escape') return;
                window.__escSeen = { prevented: e.defaultPrevented };
                p.remove(); save();
            });
            const save = () => document.querySelector('[data-testid=store-settings-save]').focus();
            document.body.appendChild(p);
            document.getElementById('esc-probe-btn').focus();
        }");

        await Page.Keyboard.PressAsync("Escape");
        var seen = await Page.EvaluateAsync<bool?>("() => window.__escSeen && window.__escSeen.prevented");
        Assert.False(seen ?? true, "The popover's Esc handler did not run, or saw a prevented event.");
        await Expect(toast).ToBeVisibleAsync(new() { Timeout = timeout });

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.Locator(".toast-placement")).ToHaveCountAsync(0, new() { Timeout = timeout });
    }
}
