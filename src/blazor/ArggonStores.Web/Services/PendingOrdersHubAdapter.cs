using ArggonStores.Shared.Products;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Services;

/// <summary>
/// Application-level adapter that exposes pending orders via a SignalR hub instead of
/// polling. Keeps a snapshot of the authoritative order list, refreshed on server push
/// and on reconnection, and observes <see cref="IAuthState"/> to connect on login and
/// disconnect on logout. Ref-counts subscribers so the hub connection only lives while
/// at least one subscriber is active.
/// </summary>
public class PendingOrdersHubAdapter : IPendingOrdersPoller
{
    private const string OrdersEndpoint =
        "/api/storefront/orders?page=1&pageSize=10&status=PendingPayment&fulfillmentMethod=Pickup";

    private readonly IOrdersHubClient _hubClient;
    private readonly IApiClient _apiClient;
    private readonly IAuthState _authState;
    private readonly ILogger<PendingOrdersHubAdapter> _logger;
    private readonly string _hubUrl;

    private readonly object _gate = new();
    private IReadOnlyList<EcommerceOrderDto> _snapshot = [];
    private int _subscribers;
    private bool _connected;
    private bool _disposed;

    public PendingOrdersHubAdapter(IOrdersHubClient hubClient, IApiClient apiClient, IAuthState authState, string hubUrl, ILogger<PendingOrdersHubAdapter> logger)
    {
        _hubClient = hubClient;
        _apiClient = apiClient;
        _authState = authState;
        _hubUrl = hubUrl;
        _logger = logger;

        _authState.OnChange += OnAuthChanged;
        _hubClient.OrderChanged += OnOrderChanged;
        _hubClient.Reconnected += OnReconnected;
    }

    public event Action? OrdersChanged;

    public IReadOnlyList<EcommerceOrderDto> GetPending()
    {
        lock (_gate)
        {
            return _snapshot;
        }
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _subscribers++;
            if (_subscribers == 1 && _authState.IsAuthenticated && !_connected)
            {
                _ = EnsureConnectedAsync();
            }
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_disposed) return;
            if (_subscribers > 0) _subscribers--;
            if (_subscribers == 0)
            {
                // Stop even when _connected never became true: the hub client may be
                // inside its bounded initial-connect retry loop and must not keep
                // attempting in the background once the last subscriber is gone.
                _connected = false;
                _ = _hubClient.StopAsync();
            }
        }
    }

    public async Task<bool> RefreshAsync()
    {
        if (!_authState.IsAuthenticated) return false;

        try
        {
            var result = await _apiClient.GetAsync<PaginatedResponse<EcommerceOrderDto>>(OrdersEndpoint);
            if (result == null) return false;

            lock (_gate)
            {
                _snapshot = result.Items;
            }

            OrdersChanged?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            if (IsUnauthorized(ex))
            {
                lock (_gate)
                {
                    _connected = false;
                }
                await _hubClient.StopAsync();
            }
            else
            {
                _logger.LogWarning(ex, "Failed to refresh pending orders from {OrdersEndpoint}", OrdersEndpoint);
            }

            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }

        _authState.OnChange -= OnAuthChanged;
        _hubClient.OrderChanged -= OnOrderChanged;
        _hubClient.Reconnected -= OnReconnected;

        try
        {
            await _hubClient.StopAsync();
        }
        catch
        {
            // Deliberate swallow: disposal must not throw even if the hub is already
            // stopped or the connection has been torn down.
        }

        if (_hubClient is IAsyncDisposable asyncDisposable)
        {
            await asyncDisposable.DisposeAsync();
        }
    }

    private void OnAuthChanged()
    {
        if (_authState.IsAuthenticated)
        {
            lock (_gate)
            {
                if (!_disposed && _subscribers > 0 && !_connected)
                {
                    _ = EnsureConnectedAsync();
                }
            }
        }
        else
        {
            lock (_gate)
            {
                _connected = false;
            }
            _ = _hubClient.StopAsync();
        }

        _ = RefreshAsync();
    }

    private void OnOrderChanged(Guid orderId, string status)
    {
        _ = RefreshAsync();
    }

    private void OnReconnected()
    {
        _ = RefreshAsync();
    }

    private async Task EnsureConnectedAsync()
    {
        try
        {
            await _hubClient.StartAsync(_hubUrl);
            lock (_gate)
            {
                if (_disposed || _subscribers <= 0 || !_authState.IsAuthenticated)
                {
                    _ = _hubClient.StopAsync();
                    return;
                }

                _connected = true;
            }
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            // Initial connect exhaustion (the hub client already retried with bounded
            // backoff) is recoverable: the next subscriber/auth event retries, and the
            // connection-state chip shows the outage in the meantime.
            _logger.LogWarning(ex, "Failed to connect to pending orders hub at {HubUrl}", _hubUrl);
            lock (_gate)
            {
                _connected = false;
            }
        }
    }

    private static bool IsUnauthorized(Exception ex) =>
        ex is ApiException { StatusCode: 401 };
}
