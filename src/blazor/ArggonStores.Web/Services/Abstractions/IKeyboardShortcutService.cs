using Microsoft.AspNetCore.Components.Web;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Service contract for keyboard shortcut handling.
/// </summary>
public interface IKeyboardShortcutService : IAsyncDisposable
{
    /// <summary>Fires when Ctrl+[0-9] is pressed; the int parameter indicates which number.</summary>
    event EventHandler<int>? CtrlNumber;
    /// <summary>Fires when the Up Arrow key is pressed.</summary>
    event EventHandler? ArrowUp;
    /// <summary>Fires when the Down Arrow key is pressed.</summary>
    event EventHandler? ArrowDown;
    /// <summary>Fires when the Delete key is pressed.</summary>
    event EventHandler? Delete;
    /// <summary>Fires when the Escape key is pressed.</summary>
    [Obsolete("Use RegisterAsync with KeyBinding(\"Escape\") instead")]
    event EventHandler? Escape;

    /// <summary>
    /// Registers a keyboard shortcut handler. Returns an IAsyncDisposable
    /// that unregisters the handler when disposed.
    /// </summary>
    Task<IAsyncDisposable> RegisterAsync(
        KeyBinding binding,
        Func<KeyboardEventArgs, Task> handler,
        int priority = 0,
        Func<bool>? canExecute = null);

    /// <summary>
    /// Starts listening for keyboard events via JS interop in the given
    /// <paramref name="scope"/>. Idempotent for the active scope; requesting a
    /// different scope re-configures the running listener (last caller wins).
    /// </summary>
    Task StartListeningAsync(KeyboardScope scope = KeyboardScope.Pos);
    /// <summary>
    /// Stops listening for keyboard events and cleans up JS interop
    /// subscriptions. A stop only applies to the scope that currently owns the
    /// listener: a layout disposing after another layout already re-scoped the
    /// listener must not kill it.
    /// </summary>
    Task StopListeningAsync(KeyboardScope scope = KeyboardScope.Pos);
}
