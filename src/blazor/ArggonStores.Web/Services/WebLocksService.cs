using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// Cross-tab mutex over the Web Locks API (<c>navigator.locks</c>), backed by the
/// <c>./js/webLocks.js</c> ES module. JS holds the named lock while the module
/// calls back into <see cref="RunLockedAsync"/> — the .NET work therefore runs
/// inside the JS-held critical section, and the lock is released when that
/// callback completes. Only one tab at a time executes the work for a given name,
/// which is what serializes cross-tab refresh POSTs onto the same persisted head.
///
/// Degradation contract (task-cross-tab-refresh-simultaneous-race): the mutex
/// must never fail or deadlock a renewal. A browser without
/// <c>navigator.locks</c> (the module resolves <c>false</c>), a module-load or
/// JS-interop failure, and a lock request refused before the callback started all
/// degrade to running the work WITHOUT the mutex — the pre-mutex behavior.
/// Environmental failures after the callback started surface the work's own
/// outcome instead of re-running it (the in-tab single-flight lock would make
/// even a pathological re-run safe, but it is never deliberately re-run).
/// </summary>
/// <remarks>
/// Registered as a singleton (one JS module import per app lifetime, like
/// <see cref="LocalStorage"/>); the <see cref="DotNetObjectReference"/> is created
/// lazily and kept for the service lifetime so every lock request reuses it.
/// </remarks>
public sealed class WebLocksService : ICrossTabLockService, IAsyncDisposable
{
    private const string ModulePath = "./js/webLocks.js";

    private readonly IJSRuntime _jsRuntime;
    private readonly ILogger<WebLocksService> _logger;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private readonly object _pendingGate = new();
    private readonly Dictionary<int, PendingOperation> _pending = new();
    private IJSObjectReference? _module;
    private DotNetObjectReference<WebLocksService>? _dotNetRef;
    private int _nextOperationId;

    public WebLocksService(IJSRuntime jsRuntime, ILogger<WebLocksService> logger)
    {
        _jsRuntime = jsRuntime;
        _logger = logger;
    }

    public async Task<T> ExecuteWithLockAsync<T>(string name, Func<Task<T>> work)
    {
        IJSObjectReference module;
        try
        {
            module = await GetModuleAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cross-tab lock module unavailable; renewal runs without the cross-tab mutex");
            return await work();
        }

        var operationId = Interlocked.Increment(ref _nextOperationId);
        T result = default!;
        var pending = new PendingOperation(async () => result = await work());
        lock (_pendingGate)
        {
            _pending[operationId] = pending;
        }

        bool lockCycleCompleted;
        try
        {
            lockCycleCompleted = await module.InvokeAsync<bool>("requestLock", name, GetDotNetRef(), operationId);
        }
        catch (Exception ex)
        {
            lock (_pendingGate)
            {
                _pending.Remove(operationId);
            }

            if (pending.HasStarted)
            {
                // The callback already picked the work up: never re-run it —
                // surface its outcome (result or exception) to this caller.
                await pending.Completion.Task;
                return result;
            }

            // The lock was never granted (environmental refusal): degrade to the
            // pre-mutex behavior instead of failing the renewal.
            _logger.LogWarning(ex, "Cross-tab lock request failed; renewal runs without the cross-tab mutex");
            return await work();
        }

        if (!lockCycleCompleted)
        {
            // Browser without navigator.locks: pre-mutex behavior, by contract.
            lock (_pendingGate)
            {
                _pending.Remove(operationId);
            }

            return await work();
        }

        try
        {
            // The JS-held lock ran our callback to completion: the work's outcome
            // (result or exception) lives in the pending operation.
            await pending.Completion.Task;
            return result;
        }
        finally
        {
            lock (_pendingGate)
            {
                _pending.Remove(operationId);
            }
        }
    }

    /// <summary>
    /// Invoked by the JS module while it holds the requested lock: runs the
    /// registered work to completion and always completes the pending operation
    /// (success or failure) — the JS promise chain resolves only afterwards, so
    /// the lock is released exactly when the work is done.
    /// </summary>
    [JSInvokable]
    public async Task RunLockedAsync(int operationId)
    {
        PendingOperation? pending;
        lock (_pendingGate)
        {
            _pending.TryGetValue(operationId, out pending);
        }

        if (pending is null)
        {
            // The caller abandoned this operation (its entry was removed); the
            // lock releases harmlessly when this callback completes.
            return;
        }

        pending.MarkStarted();
        try
        {
            await pending.Work();
            pending.Completion.SetResult(null);
        }
        catch (Exception ex)
        {
            pending.Completion.SetException(ex);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_module != null)
        {
            await _module.DisposeAsync();
        }

        _dotNetRef?.Dispose();
    }

    private async Task<IJSObjectReference> GetModuleAsync()
    {
        if (_module == null)
        {
            await _initLock.WaitAsync();
            try
            {
                if (_module == null)
                    _module = await _jsRuntime.InvokeAsync<IJSObjectReference>("import", ModulePath);
            }
            finally { _initLock.Release(); }
        }

        return _module;
    }

    private DotNetObjectReference<WebLocksService> GetDotNetRef() =>
        _dotNetRef ??= DotNetObjectReference.Create(this);

    /// <summary>
    /// One queued lock acquisition. <see cref="HasStarted"/> distinguishes "the
    /// JS-held lock ran (or is running) our callback" from "the lock was never
    /// granted" — the degradation decision hinges on it, because re-running
    /// started work would defeat the mutex the caller asked for.
    /// </summary>
    private sealed class PendingOperation
    {
        public PendingOperation(Func<Task> work) => Work = work;

        public Func<Task> Work { get; }
        public TaskCompletionSource<object?> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _started;

        public bool HasStarted => Volatile.Read(ref _started) == 1;

        public void MarkStarted() => Volatile.Write(ref _started, 1);
    }
}
