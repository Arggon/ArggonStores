using System.Collections.Concurrent;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Services;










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



            _logger.LogWarning(
                ex,
                "Keyboard command {CommandId} ({KeyBinding}) handler failed",
                command.Id, command.KeyBinding);
        }
    }

}
