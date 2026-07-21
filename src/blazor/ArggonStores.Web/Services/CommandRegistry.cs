using System.Collections.Concurrent;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Web;

namespace ArggonStores.Web.Services;

public class CommandRegistry
{
    private readonly ConcurrentDictionary<string, SortedList<int, IKeyboardCommand>> _bindings = new();

    public void Register(IKeyboardCommand command)
    {
        var list = _bindings.GetOrAdd(
            command.KeyBinding.ToString(),
            _ => new SortedList<int, IKeyboardCommand>(new DescendingComparer()));

        lock (list)
        {
            list[command.Priority] = command;
        }
    }

    public void Unregister(string commandId)
    {
        foreach (var kvp in _bindings)
        {
            var list = kvp.Value;
            lock (list)
            {
                var toRemove = list.Where(x => x.Value.Id == commandId).Select(x => x.Key).ToList();
                foreach (var key in toRemove)
                    list.Remove(key);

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
            foreach (var kvp in list)
            {
                if (kvp.Value.CanExecute())
                {
                    var command = kvp.Value;
                    _ = command.ExecuteAsync(args);
                    return true;
                }
            }
        }

        return false;
    }

    private class DescendingComparer : IComparer<int>
    {
        public int Compare(int x, int y) => y.CompareTo(x);
    }
}
