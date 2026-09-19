using System.Collections.Concurrent;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Services;

/// <summary>
/// Stores prioritized keyboard commands and dispatches key events to the first
/// executable handler. Handler faults are observed here (spec
/// keybinding-registry-059): a throwing <c>CanExecute</c> is treated as "not
/// executable" and dispatch continues with the next candidate; a throwing
/// handler is logged and the key still counts as consumed — lower-priority
/// handlers and the legacy per-key event never fire for the same keypress, so
/// a half-executed action can't be followed by a duplicate one.
/// </summary>
public class CommandRegistry
{
    private readonly ConcurrentDictionary<string, List<IKeyboardCommand>> _bindings = new();
    private readonly ILogger _logger;

    public CommandRegistry(ILogger logger)
    {
        _logger = logger;
    }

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

        // Snapshot the ordered candidates under the lock, then evaluate outside:
        // dispatch awaits the winning handler and a lock cannot span an await.
        // Register/Unregister stay confined to the UI thread, so the snapshot
        // cannot miss a concurrent mutation in practice.
        List<IKeyboardCommand> candidates;
        lock (list)
        {
            candidates = list.OrderByDescending(c => c.Priority).ToList();
        }

        foreach (var command in candidates)
        {
            if (!CanExecuteSafely(command))
                continue;

            await ExecuteSafely(command, args);
            return true;
        }

        return false;
    }

    private bool CanExecuteSafely(IKeyboardCommand command)
    {
        try
        {
            return command.CanExecute();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "CanExecute for keyboard command {CommandId} ({KeyBinding}) failed; treating as not executable",
                command.Id, command.KeyBinding);
            return false;
        }
    }

    private async Task ExecuteSafely(IKeyboardCommand command, KeyboardEventArgs args)
    {
        try
        {
            await command.ExecuteAsync(args);
        }
        catch (Exception ex)
        {
            // Observed per spec keybinding-registry-059: the fault is logged and
            // the keypress stays consumed. Raising the level here would double-log
            // failures that user-initiated handlers already record as errors.
            _logger.LogWarning(
                ex,
                "Keyboard command {CommandId} ({KeyBinding}) handler failed",
                command.Id, command.KeyBinding);
        }
    }

}
