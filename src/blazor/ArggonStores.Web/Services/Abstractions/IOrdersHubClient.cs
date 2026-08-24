namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for the SignalR hub connection to the storefront orders hub. Wraps a
/// <c>HubConnection</c> so the pending-orders adapter can be tested with a mock.
/// </summary>
public interface IOrdersHubClient
{
    /// <summary>Fires when the server reports an order status change.</summary>
    event Action<Guid, string>? OrderChanged;

    /// <summary>Fires after the hub connection has reconnected and is active again.</summary>
    event Action? Reconnected;

    /// <summary>Starts the hub connection against the given URL.</summary>
    Task StartAsync(string hubUrl, CancellationToken ct = default);

    /// <summary>Stops the hub connection.</summary>
    Task StopAsync(CancellationToken ct = default);
}
