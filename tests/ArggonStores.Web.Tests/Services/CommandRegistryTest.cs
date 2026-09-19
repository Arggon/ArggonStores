using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using Moq;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Fault isolation of <see cref="CommandRegistry"/> dispatch (spec
/// keybinding-registry-059): a handler or canExecute predicate that throws is
/// observed and logged, never escapes DispatchAsync, never cascades to other
/// handlers, and the winning keypress stays consumed.
/// </summary>
public class CommandRegistryTest
{
    private readonly Mock<ILogger> _logger = new();
    private readonly CommandRegistry _registry;

    public CommandRegistryTest()
    {
        _registry = new CommandRegistry(_logger.Object);
    }

    private static KeyboardEventArgs EscapeArgs() => new() { Key = "Escape" };

    private static KeyBinding EscapeBinding() => new("Escape");

    private sealed class FakeCommand : IKeyboardCommand
    {
        private readonly Func<Task> _handler;
        private readonly Func<bool> _canExecute;

        public FakeCommand(
            string id,
            KeyBinding binding,
            int priority,
            Func<Task> handler,
            Func<bool>? canExecute = null)
        {
            Id = id;
            KeyBinding = binding;
            Priority = priority;
            _handler = handler;
            _canExecute = canExecute ?? (() => true);
        }

        public string Id { get; }
        public KeyBinding KeyBinding { get; }
        public int Priority { get; }
        public int ExecuteCount { get; private set; }

        public bool CanExecute() => _canExecute();

        public Task ExecuteAsync(KeyboardEventArgs args)
        {
            ExecuteCount++;
            return _handler();
        }
    }

    [Fact]
    public async Task DispatchAsync_HandlerThrows_IsLoggedAsWarningAndConsumed()
    {
        _registry.Register(new FakeCommand("boom", EscapeBinding(), 100,
            () => throw new InvalidOperationException("handler exploded")));

        Exception? thrown = null;
        bool consumed = false;
        try
        {
            consumed = await _registry.DispatchAsync(EscapeArgs());
        }
        catch (Exception ex)
        {
            thrown = ex;
        }

        Assert.Null(thrown);
        Assert.True(consumed);
        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => state.ToString()!.Contains("handler failed")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task DispatchAsync_HandlerThrows_DoesNotRunLowerPriorityHandlers()
    {
        var fallback = new FakeCommand("fallback", EscapeBinding(), 50, () => Task.CompletedTask);
        _registry.Register(fallback);
        _registry.Register(new FakeCommand("boom", EscapeBinding(), 100,
            () => throw new InvalidOperationException("handler exploded")));

        var consumed = await _registry.DispatchAsync(EscapeArgs());

        Assert.True(consumed);
        Assert.Equal(0, fallback.ExecuteCount);
    }

    [Fact]
    public async Task DispatchAsync_CanExecuteThrows_TreatedAsNotExecutable_NextHandlerRuns()
    {
        var winner = new FakeCommand("winner", EscapeBinding(), 50, () => Task.CompletedTask);
        _registry.Register(winner);
        _registry.Register(new FakeCommand("bad-predicate", EscapeBinding(), 100,
            () => Task.CompletedTask,
            canExecute: () => throw new InvalidOperationException("predicate exploded")));

        var consumed = await _registry.DispatchAsync(EscapeArgs());

        Assert.True(consumed);
        Assert.Equal(1, winner.ExecuteCount);
        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => state.ToString()!.Contains("treating as not executable")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task DispatchAsync_EvaluatesHighestPriorityFirst_DespiteRegistrationOrder()
    {
        var low = new FakeCommand("low", EscapeBinding(), 50, () => Task.CompletedTask);
        var high = new FakeCommand("high", EscapeBinding(), 100, () => Task.CompletedTask);
        _registry.Register(low);
        _registry.Register(high);

        await _registry.DispatchAsync(EscapeArgs());

        Assert.Equal(0, low.ExecuteCount);
        Assert.Equal(1, high.ExecuteCount);
    }

    [Fact]
    public async Task DispatchAsync_NoExecutableHandler_ReturnsFalse()
    {
        _registry.Register(new FakeCommand("gated", EscapeBinding(), 100,
            () => Task.CompletedTask,
            canExecute: () => false));

        var consumed = await _registry.DispatchAsync(EscapeArgs());

        Assert.False(consumed);
    }
}
