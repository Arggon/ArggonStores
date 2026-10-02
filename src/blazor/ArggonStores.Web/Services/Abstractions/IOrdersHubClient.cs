using Microsoft.AspNetCore.SignalR.Client;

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

    /// <summary>
    /// Fires whenever the connection state changes. The initial connect failure path
    /// (task-signalr-initial-connect-retry) surfaces every transition — connecting,
    /// retrying, connected, disconnected — so the UI can show whether live updates
    /// are actually flowing.
    /// </summary>
    event Action? StateChanged;

    /// <summary>Current connection state; changes are announced by <see cref="StateChanged"/>.</summary>
    HubConnectionState State { get; }

    /// <summary>
    /// Starts the hub connection against the given URL. The FIRST connection is
    /// retried with bounded exponential backoff (automatic reconnect only covers
    /// established connections); when every attempt fails the exception is rethrown
    /// and the state stays recoverable via the next subscriber/auth event.
    /// </summary>
    Task StartAsync(string hubUrl, CancellationToken ct = default);

    /// <summary>Stops the hub connection and cancels any in-flight initial-connect retry.</summary>
    Task StopAsync(CancellationToken ct = default);
}
