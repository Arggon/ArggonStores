using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for the application-level pending orders poller. Owns the poll loop
/// outside the render tree so no component teardown can leak a timer (issue #127).
/// </summary>
public interface IPendingOrdersPoller : IAsyncDisposable
{
    /// <summary>Fires whenever a fresh snapshot of pending orders is available.</summary>
    event Action? OrdersChanged;

    /// <summary>Returns the latest snapshot of pending orders.</summary>
    Task<IReadOnlyList<EcommerceOrderDto>> GetPendingAsync();

    /// <summary>Fetches fresh data immediately, bypassing the poll interval. Returns <c>true</c> on success.</summary>
    Task<bool> RefreshAsync();

    /// <summary>Registers a subscriber; the poll loop runs while at least one subscriber is active.</summary>
    void Start();

    /// <summary>Unregisters a subscriber; the poll loop stops when the last subscriber leaves.</summary>
    void Stop();
}
