using Microsoft.JSInterop;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class BroadcastChannelService : IBroadcastChannelService
{
    private readonly IJSRuntime _jsRuntime;
    private IJSObjectReference? _module;
    private DotNetObjectReference<BroadcastChannelService>? _dotNetRef;

    public event Action<string>? OnMessage;

    public BroadcastChannelService(IJSRuntime jsRuntime)
    {
        _jsRuntime = jsRuntime;
    }

    public async Task InitializeAsync()
    {
        _dotNetRef = DotNetObjectReference.Create(this);
        _module = await _jsRuntime.InvokeAsync<IJSObjectReference>("import", "./js/broadcastChannel.js");
        await _module.InvokeVoidAsync("initialize", _dotNetRef);
    }

    [JSInvokable]
    public void OnChannelMessage(string type)
    {
        OnMessage?.Invoke(type);
    }

    public async Task PostMessageAsync(string type)
    {
        if (_module != null)
            await _module.InvokeVoidAsync("postMessage", type);
    }

    public async ValueTask DisposeAsync()
    {
        if (_module != null)
        {
            await _module.InvokeVoidAsync("close");
            await _module.DisposeAsync();
        }
        _dotNetRef?.Dispose();
    }
}
