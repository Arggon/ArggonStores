using Microsoft.AspNetCore.Components.Web;

namespace ArggonStores.Web.Services.Abstractions;




public interface IKeyboardShortcutService : IAsyncDisposable
{

    event EventHandler<int>? CtrlNumber;

    event EventHandler? ArrowUp;

    event EventHandler? ArrowDown;

    event EventHandler? Delete;

    [Obsolete("Use RegisterAsync with KeyBinding(\"Escape\") instead")]
    event EventHandler? Escape;





    Task<IAsyncDisposable> RegisterAsync(
        KeyBinding binding,
        Func<KeyboardEventArgs, Task> handler,
        int priority = 0,
        Func<bool>? canExecute = null);






    Task StartListeningAsync(KeyboardScope scope = KeyboardScope.Pos);






    Task StopListeningAsync(KeyboardScope scope = KeyboardScope.Pos);
}
