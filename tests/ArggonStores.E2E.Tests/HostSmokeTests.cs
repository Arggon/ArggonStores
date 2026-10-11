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
        // The fixture boots the API on a random port, but the WASM app's static
        // appsettings.Development.json hardcodes http://localhost:5000/ (fine for
        // `aspire start`, not for Aspire testing mode). Serve the real endpoint so
        // the boot session call targets the fixture's API like every other browser
        // test: a DEAD :5000 would fail fast anyway, but a HUNG one (accepting
        // socket, dead backend — e.g. a degraded dcp proxy) used to stall this
        // smoke for 30 s+ mid-suite.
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
