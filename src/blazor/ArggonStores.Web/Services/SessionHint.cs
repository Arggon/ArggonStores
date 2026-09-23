using ArggonStores.Shared.Account;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

/// <summary>
/// Reads the non-secret session hint cookie the API writes with the customer session
/// cookie (bug-storefront-session-budgets-lockout). The hint lets the bootstrap skip
/// the refresh exchange for guests — no wasted rate-limit permits, no 401 console
/// noise — while the HttpOnly session cookie remains the only credential.
///
/// Fails open: any interop failure (module missing, JS disabled) reports "a session may
/// exist", so the caller falls back to the previous always-refresh behavior and a live
/// session can never be dropped because the hint was unreadable.
/// </summary>
public sealed class SessionHint : ISessionHint
{
    private readonly IJSRuntime _jsRuntime;
    private readonly ILogger<SessionHint> _logger;
    private IJSObjectReference? _module;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    public SessionHint(IJSRuntime jsRuntime, ILogger<SessionHint> logger)
    {
        _jsRuntime = jsRuntime;
        _logger = logger;
    }

    public async ValueTask<bool> HasSessionHintAsync()
    {
        try
        {
            var module = await GetModuleAsync();
            return await module.InvokeAsync<bool>("hasCookie", AccountCookies.SessionHint);
        }
        catch (Exception ex)
        {
            // Fail open (see class remarks): an unreadable hint must not hide a session.
            _logger.LogWarning(ex, "Could not read the customer session hint; attempting the refresh exchange.");
            return true;
        }
    }

    private async Task<IJSObjectReference> GetModuleAsync()
    {
        if (_module == null)
        {
            await _initLock.WaitAsync();
            try
            {
                _module ??= await _jsRuntime.InvokeAsync<IJSObjectReference>("import", "./js/sessionHint.js");
            }
            finally
            {
                _initLock.Release();
            }
        }

        return _module;
    }
}
