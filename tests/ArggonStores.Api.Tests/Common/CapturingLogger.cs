using Microsoft.Extensions.Logging;

namespace ArggonStores.Tests.Common;

/// <summary>
/// ILogger&lt;T&gt; double that records formatted log entries so tests can assert
/// retry/alert logging behavior (e.g. the Error-level stale-window message
/// emitted by tolerant cache writes).
/// </summary>
public sealed class CapturingLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Entries.Add((logLevel, formatter(state, exception), exception));
}
