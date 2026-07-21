namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Service contract for keyboard shortcut handling. The concrete implementation also exposes
/// <c>OnCtrlK</c>, <c>OnCtrlP</c>, etc. as <c>[JSInvokable]</c> methods for JS interop callbacks.
/// </summary>
public interface IKeyboardShortcutService : IAsyncDisposable
{
    /// <summary>Fires when Ctrl+K is pressed.</summary>
    event EventHandler? CtrlK;
    /// <summary>Fires when Ctrl+P is pressed.</summary>
    event EventHandler? CtrlP;
    /// <summary>Fires when Ctrl+L is pressed.</summary>
    event EventHandler? CtrlL;
    /// <summary>Fires when Ctrl+[0-9] is pressed; the int parameter indicates which number.</summary>
    event EventHandler<int>? CtrlNumber;
    /// <summary>Fires when the Up Arrow key is pressed.</summary>
    event EventHandler? ArrowUp;
    /// <summary>Fires when the Down Arrow key is pressed.</summary>
    event EventHandler? ArrowDown;
    /// <summary>Fires when the Delete key is pressed.</summary>
    event EventHandler? Delete;
    /// <summary>Fires when the Escape key is pressed.</summary>
    event EventHandler? Escape;

    /// <summary>Starts listening for keyboard events via JS interop.</summary>
    Task StartListeningAsync();
    /// <summary>Stops listening for keyboard events and cleans up JS interop subscriptions.</summary>
    Task StopListeningAsync();
}
