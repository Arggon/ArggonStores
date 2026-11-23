using ArggonStores.Shared.Account;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Services;






public class SessionHintTest : BunitContext
{
    private SessionHint CreateService() =>
        new(Services.GetRequiredService<IJSRuntime>(), NullLogger<SessionHint>.Instance);

    [Fact]
    public async Task HasSessionHintAsync_WhenCookiePresent_ReturnsTrue()
    {
        var module = JSInterop.SetupModule("./js/sessionHint.js");
        module.Setup<bool>("hasCookie", AccountCookies.SessionHint).SetResult(true);

        Assert.True(await CreateService().HasSessionHintAsync());
    }

    [Fact]
    public async Task HasSessionHintAsync_WhenCookieAbsent_ReturnsFalse()
    {
        var module = JSInterop.SetupModule("./js/sessionHint.js");
        module.Setup<bool>("hasCookie", AccountCookies.SessionHint).SetResult(false);

        Assert.False(await CreateService().HasSessionHintAsync());
    }

    [Fact]
    public async Task HasSessionHintAsync_WhenInteropFails_FailsOpen()
    {


        JSInterop.Mode = JSRuntimeMode.Strict;

        Assert.True(await CreateService().HasSessionHintAsync());
    }
}
