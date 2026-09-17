using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

/// <summary>
/// Instance-scoped wrapper around the <c>./js/storage.js</c> ES module. The module
/// reference is cached per service instance (double-checked with a per-instance
/// semaphore) instead of in a static field, so each DI scope — and therefore each
/// bUnit test — gets its own module identity and a disposed mock from one test can
/// never leak into another (task de-static-localstorage-module-cache-for-test-isolation).
///
/// Production parity: the service is registered as a DI singleton in Blazor WASM,
/// where the singleton lives for the whole app lifetime, so the module is still
/// imported exactly once per browser session — the previous static cache bought
/// nothing extra.
/// </summary>
public sealed class LocalStorage
{
    private readonly IJSRuntime _jsRuntime;
    private IJSObjectReference? _module;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    public LocalStorage(IJSRuntime jsRuntime)
    {
        _jsRuntime = jsRuntime;
    }

    private async Task<IJSObjectReference> GetModuleAsync()
    {
        if (_module == null)
        {
            await _initLock.WaitAsync();
            try
            {
                if (_module == null)
                    _module = await _jsRuntime.InvokeAsync<IJSObjectReference>("import", "./js/storage.js");
            }
            finally { _initLock.Release(); }
        }
        return _module;
    }

    public async ValueTask<string?> GetItemAsStringAsync(string key)
    {
        var module = await GetModuleAsync();
        return await module.InvokeAsync<string?>("getItem", key);
    }

    public async ValueTask SetItemAsync<T>(string key, T value)
    {
        var module = await GetModuleAsync();
        var s = value?.ToString() ?? string.Empty;
        await module.InvokeVoidAsync("setItem", key, s);
    }

    public async ValueTask RemoveItemAsync(string key)
    {
        var module = await GetModuleAsync();
        await module.InvokeVoidAsync("removeItem", key);
    }
}
