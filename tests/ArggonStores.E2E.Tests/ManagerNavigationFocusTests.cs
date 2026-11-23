using System.Text.Json;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;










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



        await Page.SetViewportSizeAsync(390, 844);

        await HardLoadManagerPageAsync(OrdersPath);

        await AssertFocusedHeadingAsync("Pedidos");
    }

    [Fact]
    public async Task HardLoad_ManagerPage_AfterSignInViaApi_StaysAuthenticated()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();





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




        await Page.GetByLabel("Gestión de inventario").ClickAsync();
        await AssertFocusedHeadingAsync("Panel de inventario");

        await Page.GetByRole(AriaRole.Link, new() { Name = "Pedidos" }).ClickAsync();
        await AssertFocusedHeadingAsync("Pedidos");
    }

    [Fact]
    public async Task ClientSideNavigation_ManagerPage_AtMobileViewport_FocusesHeadingWithoutVisibleRing()
    {
        await ConfigureApiBaseUrlAsync();


        await SignInViaApiAsync();
        await Page.SetViewportSizeAsync(390, 844);




        await Page.GetByLabel("Gestión de inventario").ClickAsync();

        await AssertFocusedHeadingAsync("Panel de inventario");
    }





    private async Task HardLoadManagerPageAsync(string path)
    {
        await ConfigureApiBaseUrlAsync();
        await HardLoadAuthenticatedPageAsync(path);
    }

    private async Task AssertFocusedHeadingAsync(string expectedHeading)
    {
        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;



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


        Assert.Equal("none", state.GetProperty("outlineStyle").GetString());
    }
}
