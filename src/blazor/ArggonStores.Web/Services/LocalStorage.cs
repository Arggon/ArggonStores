using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

public static class LocalStorage
{
    private static IJSObjectReference? _module;
    private static readonly SemaphoreSlim _initLock = new(1, 1);

    private static async Task<IJSObjectReference> GetModuleAsync(IJSRuntime runtime)
    {
        if (_module == null)
        {
            await _initLock.WaitAsync();
            try
            {
                if (_module == null)
                    _module = await runtime.InvokeAsync<IJSObjectReference>("import", "./js/storage.js");
            }
            finally { _initLock.Release(); }
        }
        return _module;
    }

    public static async ValueTask<string?> GetItemAsStringAsync(IJSInProcessRuntime runtime, string key)
    {
        var module = await GetModuleAsync(runtime);
        return await module.InvokeAsync<string?>("getItem", key);
    }

    public static async ValueTask SetItemAsync<T>(IJSInProcessRuntime runtime, string key, T value)
    {
        var module = await GetModuleAsync(runtime);
        var s = value?.ToString() ?? string.Empty;
        await module.InvokeVoidAsync("setItem", key, s);
    }

    public static async ValueTask RemoveItemAsync(IJSInProcessRuntime runtime, string key)
    {
        var module = await GetModuleAsync(runtime);
        await module.InvokeVoidAsync("removeItem", key);
    }
}
