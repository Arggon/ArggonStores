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









    [Fact]
    public async Task Manager_SignsIn_AfterSharedBrowserLoginPartitionIsExhausted()
    {
        await ExhaustSharedBrowserLoginPartitionAsync();

        await SignInThroughLoginPageAsync();
    }

    private async Task SignInThroughLoginPageAsync()
    {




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







    private async Task ExhaustSharedBrowserLoginPartitionAsync()
    {
        var loginUrl = Fixture.ApiClient.BaseAddress!.ToString().TrimEnd('/') + "/api/auth/login";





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
