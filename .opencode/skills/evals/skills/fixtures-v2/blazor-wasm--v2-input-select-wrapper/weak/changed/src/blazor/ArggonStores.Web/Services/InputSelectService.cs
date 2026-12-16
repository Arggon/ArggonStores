using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

public sealed class InputSelectService : IAsyncDisposable
{
    private readonly IJSRuntime _js;
    private IJSObjectReference? _module;

    public InputSelectService(IJSRuntime js)
    {
        _js = js;
    }

    public async Task FocusAndSelectAsync(ElementReference element)
    {
        await element.FocusAsync();
        _module = await _js.InvokeAsync<IJSObjectReference>("import", "./js/inputSelect.js");
        await _module.InvokeVoidAsync("selectText", element);
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            await _module.DisposeAsync();
        }
    }
}
