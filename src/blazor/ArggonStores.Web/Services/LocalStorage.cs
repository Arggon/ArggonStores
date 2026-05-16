using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

/// <summary>
/// Native localStorage wrapper for Blazor WebAssembly.
/// Uses IJSInProcessRuntime for synchronous access — no JS interop complexity overhead.
/// Based on the pattern used by community packages but implemented directly to avoid external deps.
/// </summary>
public static class LocalStorage
{
    public static ValueTask<string?> GetItemAsStringAsync(IJSInProcessRuntime runtime, string key)
        => runtime.InvokeAsync<string?>("localStorage.getItem", key);

    public static ValueTask SetItemAsync<T>(IJSInProcessRuntime runtime, string key, T value)
        => runtime.InvokeVoidAsync("localStorage.setItem", key, value?.ToString() ?? string.Empty);

    public static ValueTask RemoveItemAsync(IJSInProcessRuntime runtime, string key)
        => runtime.InvokeVoidAsync("localStorage.removeItem", key);
}