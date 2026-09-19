using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Web;

namespace ArggonStores.Web.Services;

public class KeyboardShortcutService : IKeyboardShortcutService
{
    private readonly IJSRuntime _js;
    private readonly ILogger<KeyboardShortcutService> _logger;
    private readonly CommandRegistry _registry;
    private int _commandCounter;
    private IJSObjectReference? _module;
    private bool _isListening;
    private bool _disposed;

    public event EventHandler<int>? CtrlNumber;
    public event EventHandler? ArrowUp;
    public event EventHandler? ArrowDown;
    public event EventHandler? Delete;
    public event EventHandler? Escape;

    public KeyboardShortcutService(IJSRuntime js, ILogger<KeyboardShortcutService> logger)
    {
        _js = js;
        _logger = logger;
        _registry = new CommandRegistry(logger);
    }

    public async Task<IAsyncDisposable> RegisterAsync(
        KeyBinding binding,
        Func<KeyboardEventArgs, Task> handler,
        int priority = 0,
        Func<bool>? canExecute = null)
    {
        var id = $"cmd_{Interlocked.Increment(ref _commandCounter)}";
        var command = new DelegatedCommand(id, binding, priority, handler, canExecute ?? (() => true));
        _registry.Register(command);

        return new UnregisterDisposable(_registry, id);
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
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to start keyboard shortcut listener");
        }
    }

    public async Task StopListeningAsync()
    {
        if (!_isListening || _module == null) return;
        try
        {
            await _module.InvokeVoidAsync("stopListening");
            _isListening = false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to stop keyboard shortcut listener");
        }
    }

    // keyboard.js forwards these keys after its own editable-field/preventDefault
    // filtering, so the .NET side only needs to arbitrate them through the
    // registry (spec keybinding-registry-059): the highest-priority executable
    // handler runs; when nothing is registered (or none can execute) the legacy
    // per-key event fires for existing subscribers.
    [JSInvokable]
    public async Task OnCtrlNumber(int num)
    {
        // Synthetic args: keyboard.js resolves the digit from e.code because
        // Shift modifies e.key, so the binding key here is the digit string,
        // not the shifted character.
        var args = new KeyboardEventArgs { Key = num.ToString(), CtrlKey = true, ShiftKey = true };
        if (!await _registry.DispatchAsync(args))
            CtrlNumber?.Invoke(this, num);
    }

    [JSInvokable]
    public async Task OnArrowUp()
    {
        if (!await _registry.DispatchAsync(new KeyboardEventArgs { Key = "ArrowUp" }))
            ArrowUp?.Invoke(this, EventArgs.Empty);
    }

    [JSInvokable]
    public async Task OnArrowDown()
    {
        if (!await _registry.DispatchAsync(new KeyboardEventArgs { Key = "ArrowDown" }))
            ArrowDown?.Invoke(this, EventArgs.Empty);
    }

    [JSInvokable]
    public async Task OnDelete()
    {
        if (!await _registry.DispatchAsync(new KeyboardEventArgs { Key = "Delete" }))
            Delete?.Invoke(this, EventArgs.Empty);
    }

    [JSInvokable]
    public async Task OnEscape()
    {
        var args = new KeyboardEventArgs { Key = "Escape" };
        var consumed = await _registry.DispatchAsync(args);
        if (!consumed)
            Escape?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        if (_isListening && _module != null)
        {
            try { await _module.InvokeVoidAsync("stopListening"); }
            catch (Exception ex) { _logger.LogWarning(ex, "Failed to stop keyboard shortcut listener during dispose"); }
        }
        if (_module != null)
        {
            try { await _module.DisposeAsync(); }
            catch (Exception ex) { _logger.LogWarning(ex, "Failed to dispose keyboard shortcut module"); }
        }
    }

    private class DelegatedCommand : IKeyboardCommand
    {
        public string Id { get; }
        public KeyBinding KeyBinding { get; }
        public int Priority { get; }
        private readonly Func<KeyboardEventArgs, Task> _handler;
        private readonly Func<bool> _canExecute;

        public DelegatedCommand(string id, KeyBinding binding, int priority,
            Func<KeyboardEventArgs, Task> handler, Func<bool> canExecute)
        {
            Id = id;
            KeyBinding = binding;
            Priority = priority;
            _handler = handler;
            _canExecute = canExecute;
        }

        public bool CanExecute() => _canExecute();
        public Task ExecuteAsync(KeyboardEventArgs args) => _handler(args);
    }

    private class UnregisterDisposable : IAsyncDisposable
    {
        private readonly CommandRegistry _registry;
        private readonly string _commandId;
        private bool _disposed;

        public UnregisterDisposable(CommandRegistry registry, string commandId)
        {
            _registry = registry;
            _commandId = commandId;
        }

        public ValueTask DisposeAsync()
        {
            if (_disposed) return ValueTask.CompletedTask;
            _disposed = true;
            _registry.Unregister(_commandId);
            return ValueTask.CompletedTask;
        }
    }
}
