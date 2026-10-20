using System.Text.Json;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// Regression coverage for bug-manager-focus-ring-visible-sobre-h1-al-navegar:
// Blazor's FocusOnNavigate (App.razor) focuses the page <h1> after every navigation by
// setting tabindex="-1" and calling focus({preventScroll:true}) — the framework's
// focusBySelector in blazor.webassembly.js. Chromium treats that programmatic focus as
// :focus-visible and paints the user-agent outline over the heading, so a ring stays
// visible right after navigating. The fix (Styles/app.css) drops only the visual ring;
// the focus itself must stay, because assistive tech announces the heading it lands on.
// These tests pin both halves: the focus lands on the page heading and the computed
// outline is not painted.
[Trait("Category", "E2E")]
public sealed class ManagerNavigationFocusTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string OrdersPath = "/inventory/orders";
    private const string DashboardPath = "/inventory";

    [Fact]
    public async Task HardLoad_ManagerPage_FocusesHeadingWithoutVisibleRing()
    {
        await HardLoadManagerPageAsync(OrdersPath);

        await AssertFocusedHeadingAsync("Pedidos");
    }

    [Fact]
    public async Task HardLoad_ManagerPage_AtMobileViewport_FocusesHeadingWithoutVisibleRing()
    {
        // Mobile is where the persistent ring was reported alongside desktop; the
        // focus/outline behavior itself is viewport-independent, but the 390x844
        // layout is worth pinning since mobile renders a different sidebar/menu.
        await Page.SetViewportSizeAsync(390, 844);

        await HardLoadManagerPageAsync(OrdersPath);

        await AssertFocusedHeadingAsync("Pedidos");
    }

    [Fact]
    public async Task HardLoad_ManagerPage_AfterSignInViaApi_StaysAuthenticated()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        // The POS boot rotated the API-login refresh token and the app persisted the
        // replacement; the hard load must reuse that stored token. Replaying the consumed
        // API-login token makes /api/auth/refresh answer 401, the app clear the session and
        // the manager layout bounce to /login — the regression this test pins.
        await HardLoadAuthenticatedPageAsync(OrdersPath);

        Assert.True(
            Page.Url.Contains(OrdersPath, StringComparison.Ordinal),
            $"Expected the hard load to stay on {OrdersPath}, but the app landed on {Page.Url}.");
        await AssertFocusedHeadingAsync("Pedidos");
    }

    [Fact]
    public async Task ClientSideNavigation_ManagerPage_FocusesHeadingWithoutVisibleRing()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        // Walk the normal in-app path: POS header link into the manager area, then the
        // sidebar "Pedidos" link. Both are router navigations (no document reload), so
        // no init script replays and the session stays the one the app authenticated.
        await Page.GetByLabel("Gestión de Inventario").ClickAsync();
        await AssertFocusedHeadingAsync("Panel de Inventario");

        await Page.GetByRole(AriaRole.Link, new() { Name = "Pedidos" }).ClickAsync();
        await AssertFocusedHeadingAsync("Pedidos");
    }

    [Fact]
    public async Task ClientSideNavigation_ManagerPage_AtMobileViewport_FocusesHeadingWithoutVisibleRing()
    {
        await ConfigureApiBaseUrlAsync();
        // Sign in at the default viewport (the POS cart this waits for is only visible
        // there), then switch to the reported mobile width.
        await SignInViaApiAsync();
        await Page.SetViewportSizeAsync(390, 844);

        // At 390x844 the manager sidebar is off-canvas, so the reachable client-side
        // path into manager pages is the POS header link; the heading must still take
        // the focus without painting a ring.
        await Page.GetByLabel("Gestión de Inventario").ClickAsync();

        await AssertFocusedHeadingAsync("Panel de Inventario");
    }

    // Hard-loading a route needs a live session in localStorage BEFORE the document runs.
    // HardLoadAuthenticatedPageAsync seeds it through the API once, and its guarded init
    // script keeps every later document on the rotated token the app persisted instead of
    // replaying the consumed API-login token (see PlaywrightPageTestBase).
    private async Task HardLoadManagerPageAsync(string path)
    {
        await ConfigureApiBaseUrlAsync();
        await HardLoadAuthenticatedPageAsync(path);
    }

    private async Task AssertFocusedHeadingAsync(string expectedHeading)
    {
        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;

        // FocusOnNavigate focuses the <h1> right after the route renders; wait for the
        // expected heading to actually hold the focus before reading the live DOM.
        await Page.WaitForFunctionAsync(
            """
            (expected) => {
                const el = document.activeElement;
                return !!el
                    && el.tagName === 'H1'
                    && el.hasAttribute('tabindex')
                    && (el.textContent ?? '').trim() === expected;
            }
            """,
            expectedHeading,
            new() { Timeout = timeout });

        var state = await Page.EvaluateAsync<JsonElement>(
            """
            () => {
                const el = document.activeElement;
                const style = getComputedStyle(el);
                return {
                    tagName: el.tagName,
                    tabindex: el.getAttribute('tabindex'),
                    text: (el.textContent ?? '').trim(),
                    outlineStyle: style.outlineStyle,
                };
            }
            """);

        Assert.Equal("H1", state.GetProperty("tagName").GetString());
        Assert.Equal("-1", state.GetProperty("tabindex").GetString());
        Assert.Equal(expectedHeading, state.GetProperty("text").GetString());
        // Chromium renders its user-agent focus ring as an `auto` outline; `none`
        // means the programmatically focused heading paints no ring (the regression).
        Assert.Equal("none", state.GetProperty("outlineStyle").GetString());
    }
}
