using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;






public abstract class CartStateBase<TItem> : IAsyncDisposable, IDisposable
{
    private readonly List<TItem> _items = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;



    internal const double DebounceDelayMilliseconds = 500;


    private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(DebounceDelayMilliseconds);







    private readonly ITimer _persistTimer;
    private bool _persistPending;



    protected readonly LocalStorage Storage;
    protected readonly ILogger Logger;


    public IReadOnlyList<TItem> Items => _items;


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



                }
            },
            null,
            DebounceDelay,
            Timeout.InfiniteTimeSpan);
    }


    public abstract Task InitializeAsync();


    protected abstract Task PersistAsync();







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


        }
    }











    public async Task FlushPendingPersistAsync()
    {
        try
        {
            await FlushPendingPersistCoreAsync();
        }
        catch (JSDisconnectedException)
        {



        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to persist cart to storage; keeping in-memory cart");


            throw;
        }
    }




    internal async Task FlushPendingPersistAndSwallowAsync()
    {
        try
        {
            await FlushPendingPersistCoreAsync();
        }
        catch (JSDisconnectedException)
        {

        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to persist cart to storage; keeping in-memory cart");
        }
    }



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








    protected void NotifyStateChanged() => GuardedOnChange.Invoke(OnChange, Logger, "Cart state");


    protected List<TItem> MutableItems => _items;


    protected static decimal RoundMoney(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public void Dispose()
    {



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



                await FlushPendingPersistAndSwallowAsync();
            }
            catch (JSDisconnectedException)
            {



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
