using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

/// <summary>
/// bug-logout-reload-session: "Cerrar sesión" must survive a reload. The customer
/// session lives in an HttpOnly refresh cookie, so a sign-out that only drops the
/// in-memory access token is undone by the next hard load. Staff sessions live in
/// localStorage and already go through <c>AuthState.Logout</c>, which revokes the
/// refresh head and removes it; the manager case pins that path so a shared-logout
/// change cannot regress it.
/// </summary>
[Trait("Category", "E2E")]
public sealed class LogoutReloadSessionTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string CustomerPassword = "Passw0rd1!";

    [Fact]
    public async Task Client_Logout_ThenReload_ProtectedPageShowsSignIn()
    {
        await Page.SetViewportSizeAsync(1280, 800);
        await ConfigureApiBaseUrlAsync();
        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        var email = $"e2e-logout-{Guid.NewGuid():N}@example.com";

        await RegisterCustomerAsync(email, timeout);

        var loggedOut = Page.WaitForResponseAsync(
            r => r.Url.Contains("/api/account/logout", StringComparison.Ordinal) && r.Request.Method == "POST",
            new() { Timeout = timeout });
        await Page.GetByTestId("header-sign-out").ClickAsync();
        var logoutResponse = await loggedOut;
        // Status only: the body is gone once the click's render replaces the document
        // resource Playwright associated with the response.
        Assert.True(
            logoutResponse.Ok,
            $"POST /api/account/logout failed with status {logoutResponse.Status}");

        await Expect(Page.GetByTestId("header-sign-out")).ToHaveCountAsync(0, new() { Timeout = timeout });

        // Hard load of the same protected page. The refresh cookie and the session
        // hint must be gone, so the gate renders the sign-in panel instead of the profile.
        await Page.ReloadAsync();
        await WaitForBlazorInteractiveAsync();

        await Expect(Page.GetByTestId("account-auth-gate")).ToBeVisibleAsync(new() { Timeout = timeout });
        await Expect(Page.GetByTestId("account-profile-page")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("header-sign-out")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Manager_Logout_ThenReload_ProtectedPageRedirectsToLogin()
    {
        // Seeded admin is a Manager (E2EAppHostFixture seed-default-role). POS and
        // manager layouts both call AuthState.Logout; this covers that shared path.
        await ConfigureApiBaseUrlAsync();
        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;

        await SignInViaApiAsync();

        var loggedOut = Page.WaitForResponseAsync(
            r => r.Url.Contains("/api/auth/logout", StringComparison.Ordinal) && r.Request.Method == "POST",
            new() { Timeout = timeout });
        await Page.GetByRole(AriaRole.Button, new() { Name = "Cerrar sesión" }).ClickAsync();
        var logoutResponse = await loggedOut;
        Assert.True(
            logoutResponse.Ok,
            $"POST /api/auth/logout failed with status {logoutResponse.Status}");

        await Expect(Page).ToHaveURLAsync(new Regex("/login$"), new() { Timeout = timeout });

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/pos");
        await WaitForBlazorInteractiveAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/login$"), new() { Timeout = timeout });
        await Expect(Page.GetByTestId("login-username")).ToBeVisibleAsync(new() { Timeout = timeout });
        await Expect(Page.Locator("#pos-cart")).ToHaveCountAsync(0);
    }

    private async Task RegisterCustomerAsync(string email, float timeout)
    {
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/account/register");
        await WaitForBlazorInteractiveAsync();

        await Page.GetByTestId("account-register-name").FillAsync("E2E Shopper");
        await Page.GetByTestId("account-register-email").FillAsync(email);
        await Page.GetByTestId("account-register-password").FillAsync(CustomerPassword);
        await Page.GetByTestId("account-register-password-confirm").FillAsync(CustomerPassword);
        await Page.GetByTestId("account-register-submit").ClickAsync();

        await Expect(Page.GetByTestId("account-profile-page")).ToBeVisibleAsync(new() { Timeout = timeout });
    }
}
