using Microsoft.JSInterop;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class KeyboardShortcutService : IKeyboardShortcutService
{
    private readonly IJSRuntime _js;
    private IJSObjectReference? _module;
    private bool _isListening;
    private bool _disposed;

    public event EventHandler? CtrlK;
    public event EventHandler? CtrlP;
    public event EventHandler? CtrlL;
    public event EventHandler<int>? CtrlNumber;
    public event EventHandler? ArrowUp;
    public event EventHandler? ArrowDown;
    public event EventHandler? Delete;
    public event EventHandler? Escape;

    public KeyboardShortcutService(IJSRuntime js)
    {
        _js = js;
    }

    public async Task StartListeningAsync()
    {
        if (_isListening) return;
        try
        {
            _module = await _js.InvokeAsync<IJSObjectReference>("import", "./js/keyboard.js");
            await _module.InvokeVoidAsync("startListening", DotNetObjectReference.Create(this));
            _isListening = true;
        }
        catch { }
    }

    public async Task StopListeningAsync()
    {
        if (!_isListening || _module == null) return;
        try
        {
            await _module.InvokeVoidAsync("stopListening");
            _isListening = false;
        }
        catch { }
    }

    [JSInvokable]
    public void OnCtrlK() => CtrlK?.Invoke(this, EventArgs.Empty);

    [JSInvokable]
    public void OnCtrlP() => CtrlP?.Invoke(this, EventArgs.Empty);

    [JSInvokable]
    public void OnCtrlL() => CtrlL?.Invoke(this, EventArgs.Empty);

    [JSInvokable]
    public void OnCtrlNumber(int num) => CtrlNumber?.Invoke(this, num);

    [JSInvokable]
    public void OnArrowUp() => ArrowUp?.Invoke(this, EventArgs.Empty);

    [JSInvokable]
    public void OnArrowDown() => ArrowDown?.Invoke(this, EventArgs.Empty);

    [JSInvokable]
    public void OnDelete() => Delete?.Invoke(this, EventArgs.Empty);

    [JSInvokable]
    public void OnEscape() => Escape?.Invoke(this, EventArgs.Empty);

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        if (_isListening && _module != null)
        {
            try { await _module.InvokeVoidAsync("stopListening"); } catch { }
        }
        if (_module != null)
        {
            try { await _module.DisposeAsync(); } catch { }
        }
    }
}
