using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

/// <summary>
/// Abstract base class for cart state management with localStorage persistence
/// and reactive notifications via <see cref="OnChange"/>.
/// </summary>
/// <typeparam name="TItem">The type of item stored in the cart.</typeparam>
public abstract class CartStateBase<TItem> : IDisposable
{
    private readonly List<TItem> _items = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;

    protected readonly IJSRuntime JsRuntime;

    /// <summary>Gets the current list of items in the cart.</summary>
    public IReadOnlyList<TItem> Items => _items;

    /// <summary>Fires when the cart state changes.</summary>
    public event Action? OnChange;

    protected CartStateBase(IJSRuntime jsRuntime)
    {
        JsRuntime = jsRuntime;
    }

    /// <summary>Loads the persisted cart from storage on app startup.</summary>
    public abstract Task InitializeAsync();

    /// <summary>Persists the current cart state to storage.</summary>
    protected abstract Task PersistAsync();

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

    /// <summary>Notifies listeners that the cart state has changed.</summary>
    protected void NotifyStateChanged()
    {
        try
        {
            OnChange?.Invoke();
        }
        catch (Exception ex)
        {
            // Error isolation: a failing subscriber must not crash the state container.
            System.Diagnostics.Debug.WriteLine($"[CartState] OnChange subscriber error: {ex}");
        }
    }

    /// <summary>Provides mutable access to the items list for derived classes.</summary>
    protected List<TItem> MutableItems => _items;

    /// <summary>Rounds a money amount to two decimal places, away from zero.</summary>
    protected static decimal RoundMoney(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public void Dispose()
    {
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
