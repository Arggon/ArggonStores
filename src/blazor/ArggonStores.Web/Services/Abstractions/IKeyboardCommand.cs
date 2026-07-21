using Microsoft.AspNetCore.Components.Web;

namespace ArggonStores.Web.Services.Abstractions;

public interface IKeyboardCommand
{
    string Id { get; }
    KeyBinding KeyBinding { get; }
    int Priority { get; }
    bool CanExecute();
    Task ExecuteAsync(KeyboardEventArgs args);
}
