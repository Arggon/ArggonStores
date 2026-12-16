public sealed class ToastService(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? _module;
    public async Task ShowAsync(string message, CancellationToken ct = default)
    {
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/toast.js");
        await _module.InvokeVoidAsync("show", ct, message);
    }
    public async ValueTask DisposeAsync() { if (_module is not null) await _module.DisposeAsync(); }
}
