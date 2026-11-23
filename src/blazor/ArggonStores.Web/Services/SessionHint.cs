using ArggonStores.Shared.Account;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;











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
