using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;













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
