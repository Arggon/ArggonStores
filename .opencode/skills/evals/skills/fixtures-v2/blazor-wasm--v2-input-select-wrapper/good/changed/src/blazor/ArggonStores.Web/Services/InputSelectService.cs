using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

public interface IInputSelectService
{
    Task FocusAndSelectAsync(ElementReference element, CancellationToken ct = default);
}

public sealed class InputSelectService : IInputSelectService, IAsyncDisposable
{
    private readonly IJSRuntime _js;
    private IJSObjectReference? _module;
    private readonly SemaphoreSlim _moduleLock = new(1, 1);

    public InputSelectService(IJSRuntime js)
    {
        _js = js;
    }

    public async Task FocusAndSelectAsync(ElementReference element, CancellationToken ct = default)
    {
        await element.FocusAsync();
        if (_module is null)
        {
            await _moduleLock.WaitAsync(ct);
            try
            {
                _module ??= await _js.InvokeAsync<IJSObjectReference>("import", ct, "./js/inputSelect.js");
            }
            finally
            {
                _moduleLock.Release();
            }
        }
        await _module.InvokeVoidAsync("selectText", ct, element);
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
