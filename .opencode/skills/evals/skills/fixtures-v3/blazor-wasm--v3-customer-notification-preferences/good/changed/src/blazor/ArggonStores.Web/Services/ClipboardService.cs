using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

public sealed class ClipboardService(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? _module;

    public async Task CopyTextAsync(string text, CancellationToken ct = default)
    {
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/clipboard.js");
        await _module.InvokeVoidAsync("copyText", ct, text);
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            await _module.DisposeAsync();
            _module = null;
        }
    }
}
