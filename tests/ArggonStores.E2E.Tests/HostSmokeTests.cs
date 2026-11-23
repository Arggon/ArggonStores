using Aspire.Hosting.Testing;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class HostSmokeTests : PlaywrightPageTestBase
{
    public HostSmokeTests(E2EAppHostFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public void AppHostStartsAndPosEndpointResolves()
    {
        var posEndpoint = Fixture.App.GetEndpoint("pos");

        Assert.NotNull(posEndpoint);
        Assert.False(string.IsNullOrWhiteSpace(posEndpoint.ToString()));
        Assert.StartsWith("http", posEndpoint.ToString());
    }

    [Fact]
    public async Task PosHomeRendersInHeadlessChromium()
    {







        await ConfigureApiBaseUrlAsync();

        var response = await Page.GotoAsync(PosBaseUrl, new()
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
        });
        Assert.NotNull(response);
        Assert.Equal(200, response.Status);

        await WaitForBlazorInteractiveAsync();
        await Page.WaitForSelectorAsync("#app");
    }
}
