using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class PosLoginTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    [Fact]
    public async Task Manager_SignsIn_AndReachesPosHome()
    {
        // The fixture boots the API on a random port, but the WASM app's static
        // appsettings.Development.json hardcodes http://localhost:5000/ (fine for
        // `aspire start`, not for Aspire testing mode). Serve the real endpoint
        // so the browser talks to the live API instead of a dead port.
        await ConfigureApiBaseUrlAsync();

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/login");
        await WaitForBlazorInteractiveAsync();

        await Page.GetByTestId("login-username").FillAsync("admin");
        await Page.GetByTestId("login-password").FillAsync("admin123");
        await Page.GetByTestId("login-submit").ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/$"));

        await Page.WaitForSelectorAsync("#pos-cart", new()
        {
            State = WaitForSelectorState.Visible,
            Timeout = (float)E2EAppHostFixture.DefaultTimeout.TotalMilliseconds,
        });
    }
}

