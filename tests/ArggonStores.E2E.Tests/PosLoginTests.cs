using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class PosLoginTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    [Fact]
    public async Task Manager_SignsIn_AndReachesPosHome()
    {
        await SignInThroughLoginPageAsync();
    }

    // Regression coverage for bug-e2e-suite-exhausts-login-rate-limit-budget: the
    // suite used to drain the single shared browser Login budget before the manager
    // block signed in, so the browser login answered 429 Retry-After: 900 and never
    // reached the POS. The drain is reproduced with an UNROUTED browser context — the
    // whole suite's browser traffic before the fix — and the test then proves its own
    // browser is unaffected: PlaywrightPageTestBase routes this context's /api/**
    // requests through a private per-test X-Forwarded-For partition, so removing that
    // route makes this test fail whatever order the suite runs in.
    [Fact]
    public async Task Manager_SignsIn_AfterSharedBrowserLoginPartitionIsExhausted()
    {
        await ExhaustSharedBrowserLoginPartitionAsync();

        await SignInThroughLoginPageAsync();
    }

    private async Task SignInThroughLoginPageAsync()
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

        await Expect(Page).ToHaveURLAsync(new Regex("/pos$"));

        await Page.WaitForSelectorAsync("#pos-cart", new()
        {
            State = WaitForSelectorState.Visible,
            Timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds,
        });
    }

    // Fills the loopback Login budget (Development: 10 attempts / 15 min) from a
    // browser context with no per-test partition route, so every request lands in the
    // bucket the suite shared before the fix. The wrong password guarantees no tokens
    // are issued; the loop runs until the API actually answers 429, tolerating permits
    // already consumed by the page's own anonymous /api/account/refresh, and fails if
    // the limiter never engages (a disabled limiter would make the partition moot).
    private async Task ExhaustSharedBrowserLoginPartitionAsync()
    {
        var loginUrl = Fixture.ApiClient.BaseAddress!.ToString().TrimEnd('/') + "/api/auth/login";

        // A browser context that only inherits the test's browser, NOT its context
        // routes, so this page's /api/** requests stay on the connection's own
        // rate-limit partition — what the full suite's browser traffic looked like
        // before the per-test partition in PlaywrightPageTestBase.
        await using var context = await Browser.NewContextAsync();
        var page = await context.NewPageAsync();
        await page.GotoAsync(PosBaseUrl, new() { WaitUntil = WaitUntilState.DOMContentLoaded });

        for (var attempt = 0; attempt < 15; attempt++)
        {
            var status = await page.EvaluateAsync<int>(
                """
                async (url) => {
                    const response = await fetch(url, {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({ username: 'admin', password: 'wrong-password' }),
                    });
                    return response.status;
                }
                """,
                loginUrl);

            if (status == 429)
            {
                return;
            }

            Assert.Equal(401, status);
        }

        Assert.Fail(
            "The shared browser Login partition never answered 429; the E2E stack's Login rate limiter is not enforcing its budget.");
    }
}
