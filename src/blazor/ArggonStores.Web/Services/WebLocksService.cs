using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;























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


                await pending.Completion.Task;
                return result;
            }



            _logger.LogWarning(ex, "Cross-tab lock request failed; renewal runs without the cross-tab mutex");
            return await work();
        }

        if (!lockCycleCompleted)
        {

            lock (_pendingGate)
            {
                _pending.Remove(operationId);
            }

            return await work();
        }

        try
        {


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
