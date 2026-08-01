using System.Collections.Concurrent;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Web;

namespace ArggonStores.Web.Services;

public class CommandRegistry
{
    private readonly ConcurrentDictionary<string, List<IKeyboardCommand>> _bindings = new();

    public void Register(IKeyboardCommand command)
    {
        var list = _bindings.GetOrAdd(
            command.KeyBinding.ToString(),
            _ => new List<IKeyboardCommand>());

        lock (list)
        {
            list.Add(command);
        }
    }

    public void Unregister(string commandId)
    {
        foreach (var kvp in _bindings)
        {
            var list = kvp.Value;
            lock (list)
            {
                list.RemoveAll(x => x.Id == commandId);

                if (list.Count == 0)
                    _bindings.TryRemove(kvp.Key, out _);
            }
        }
    }

    public async Task<bool> DispatchAsync(KeyboardEventArgs args)
    {
        if (!_bindings.TryGetValue(KeyBinding.FromEventArgs(args).ToString(), out var list))
            return false;

        lock (list)
        {
            foreach (var command in list.OrderByDescending(c => c.Priority))
            {
                if (command.CanExecute())
                {
                    _ = command.ExecuteAsync(args);
                    return true;
                }
            }
        }

        return false;
    }

}
