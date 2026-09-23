using ArggonStores.Shared.Account;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// The session hint probe (bug-storefront-session-budgets-lockout): it reads the
/// non-secret marker cookie the API writes with the customer session cookie, and it
/// fails open — an unreadable hint must never hide a live session.
/// </summary>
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
        // Strict mode: the module import is unplanned, so the invocation throws — the
        // probe must report "a session may exist" instead of dropping it.
        JSInterop.Mode = JSRuntimeMode.Strict;

        Assert.True(await CreateService().HasSessionHintAsync());
    }
}
