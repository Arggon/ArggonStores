using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

/// <summary>
/// Abstract base class for cart state management with localStorage persistence
/// and reactive notifications via <see cref="OnChange"/>.
/// </summary>
/// <typeparam name="TItem">The type of item stored in the cart.</typeparam>
public abstract class CartStateBase<TItem> : IAsyncDisposable, IDisposable
{
    private readonly List<TItem> _items = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;

    // Exposed to tests (InternalsVisibleTo ArggonStores.Web.Tests) so FakeTimeProvider
    // can advance exactly to the debounce boundary deterministically.
    internal const double DebounceDelayMilliseconds = 500;
    // Single source of truth for the debounce due time; DebounceDelayMilliseconds stays
    // as the test-facing knob (FakeTimeProvider advances exactly this boundary).
    private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(DebounceDelayMilliseconds);
    // One-shot trailing-edge debounce (design D3, OpenSpec 231): mutations schedule a save instead
    // of writing to storage on every change, so a burst of rapid mutations coalesces into
    // a single serialize + JS interop write. Due time is re-armed via Change on every
    // SchedulePersist, so each (re)start arms exactly one trailing-edge write after
    // DebounceDelayMilliseconds of quiet. The pending save is flushed on dispose and
    // before storage reads (InitializeAsync), so the last mutation is never lost.
    // Created via TimeProvider.CreateTimer so tests can drive the clock with FakeTimeProvider.
    private readonly ITimer _persistTimer;
    private bool _persistPending;

    // Instance-scoped LocalStorage wrapper (DI singleton in prod; per-test instance
    // in bUnit so the JS module mock never leaks across tests).
    protected readonly LocalStorage Storage;
    protected readonly ILogger Logger;

    /// <summary>Gets the current list of items in the cart.</summary>
    public IReadOnlyList<TItem> Items => _items;

    /// <summary>Fires when the cart state changes.</summary>
    public event Action? OnChange;

    protected CartStateBase(LocalStorage storage, ILogger logger, TimeProvider? timeProvider = null)
    {
        Storage = storage;
        Logger = logger;
        _persistTimer = (timeProvider ?? TimeProvider.System).CreateTimer(
            _ =>
            {
                try
                {
                    _ = FlushPendingPersistAndSwallowAsync();
                }
                catch
                {
                    // Deliberate swallow (teardown race): the timer may fire during disposal —
                    // never let the timer handler crash the app. Failures inside the flush
                    // itself are logged by FlushPendingPersistAsync.
                }
            },
            null,
            DebounceDelay,
            Timeout.InfiniteTimeSpan);
    }

    /// <summary>Loads the persisted cart from storage on app startup.</summary>
    public abstract Task InitializeAsync();

    /// <summary>Persists the current cart state to storage.</summary>
    protected abstract Task PersistAsync();

    /// <summary>
    /// Schedules a debounced persistence of the current cart (design D3): the write runs
    /// once the cart has been quiet for the debounce window, coalescing rapid mutations
    /// into a single storage write. Must be called instead of <see cref="PersistAsync"/>
    /// from mutation paths.
    /// </summary>
    protected void SchedulePersist()
    {
        if (_disposed)
            return;

        _persistPending = true;
        try
        {
            _persistTimer.Change(DebounceDelay, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // Disposal raced this mutation (teardown only); the pending flag
            // ensures the dispose-time flush still persists the cart.
        }
    }

    /// <summary>
    /// Writes the cart immediately if a debounced save is still pending (flush-on-dispose,
    /// design D3). Also called before storage reads so a read can never race an unwritten
    /// mutation. Persistence failures are logged; the in-memory cart stays usable.
    /// On the awaited explicit path a persistence failure is rethrown to the caller after
    /// logging (issue #260) so a failed flush can never masquerade as a successful no-op.
    /// Internal consumers (debounce timer, dispose flush, flush-before-read in
    /// InitializeAsync) use <see cref="FlushPendingPersistAndSwallowAsync"/> and keep the
    /// log-and-continue behavior.
    /// </summary>
    public async Task FlushPendingPersistAsync()
    {
        try
        {
            await FlushPendingPersistCoreAsync();
        }
        catch (JSDisconnectedException)
        {
            // Circuit/app teardown mid-write: nothing to persist to anymore.
            // Silent catch per official Blazor guidance for JSDisconnectedException
            // during disposal — https://learn.microsoft.com/en-us/aspnet/core/blazor/javascript-interoperability/call-javascript-from-dotnet
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to persist cart to storage; keeping in-memory cart");
            // Issue #260: surface the failure to awaited explicit flush callers
            // (tests included) after logging.
            throw;
        }
    }

    // Log-and-continue wrapper for internal callers (debounce timer, dispose flush,
    // InitializeAsync flush-before-read): a persistence failure is logged but never
    // propagates — issue #260 keeps the rethrow on the public awaited flush only.
    internal async Task FlushPendingPersistAndSwallowAsync()
    {
        try
        {
            await FlushPendingPersistCoreAsync();
        }
        catch (JSDisconnectedException)
        {
            // Silent: teardown mid-write, nothing to persist to anymore.
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to persist cart to storage; keeping in-memory cart");
        }
    }

    // Shared core: clears the pending flag and runs PersistAsync, letting any
    // persistence exception propagate to the chosen failure policy above.
    internal async Task FlushPendingPersistCoreAsync()
    {
        if (_disposed)
            return;

        await RunGatedAsync(async () =>
        {
            if (!_persistPending)
                return;

            _persistPending = false;
            await PersistAsync();
        });
    }

    /// <summary>
    /// Serializes a full cart mutation sequence (mutate → persist → notify) so concurrent
    /// callers cannot interleave. Not reentrant: an operation that itself calls
    /// <see cref="RunGatedAsync"/> will deadlock.
    /// </summary>
    protected async Task RunGatedAsync(Func<Task> operation)
    {
        await _gate.WaitAsync();
        try
        {
            await operation();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Notifies listeners that the cart state has changed. Delegates to the shared
    /// per-subscriber guard (spec state-container-error-isolation-105): a throwing
    /// subscriber is logged and skipped while co-subscribers later in the invocation
    /// list are still notified. The "Cart state" source keeps the spec-pinned
    /// "Cart state OnChange subscriber threw" log message.
    /// </summary>
    protected void NotifyStateChanged() => GuardedOnChange.Invoke(OnChange, Logger, "Cart state");

    /// <summary>Provides mutable access to the items list for derived classes.</summary>
    protected List<TItem> MutableItems => _items;

    /// <summary>Rounds a money amount to two decimal places, away from zero.</summary>
    protected static decimal RoundMoney(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public void Dispose()
    {
        // Synchronous teardown: stops the debounce timer only. The pending save cannot be
        // awaited here — async flushing goes through <see cref="DisposeAsync"/> (the DI
        // container calls it for IAsyncDisposable services).
        if (!_disposed)
        {
            _persistTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _persistTimer.Dispose();
        }

        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    public async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _persistTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _persistTimer.Dispose();

            try
            {
                // Flush-on-dispose (design D3): the last mutation must never be lost.
                // Internal swallow wrapper: teardown must never throw (issue #260 keeps
                // the rethrow on the public awaited flush only).
                await FlushPendingPersistAndSwallowAsync();
            }
            catch (JSDisconnectedException)
            {
                // Flush itself tolerates this; kept defensive for teardown races.
                // Silent catch per official Blazor guidance for JSDisconnectedException
                // during disposal — https://learn.microsoft.com/en-us/aspnet/core/blazor/javascript-interoperability/call-javascript-from-dotnet
            }
        }

        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
            return;

        if (disposing)
        {
            OnChange = null;
        }

        _disposed = true;
    }
}
