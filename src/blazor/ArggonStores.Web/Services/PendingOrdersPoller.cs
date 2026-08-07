using System.Net;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// Application-level poller for pending pickup orders. Runs a single sequential
/// async loop with virtual-time-aware delays (no <c>System.Timers.Timer</c>, no
/// overlapping cycles, no zombie timers). Observes <see cref="IAuthState"/> and
/// stops issuing requests entirely when there is no active session.
/// </summary>
public class PendingOrdersPoller : IPendingOrdersPoller
{
    private static readonly TimeSpan BaseInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaxInterval = TimeSpan.FromMinutes(2);
    private const string OrdersEndpoint =
        "/api/storefront/orders?page=1&pageSize=10&status=PendingPayment&fulfillmentMethod=Pickup";

    private readonly IApiClient _apiClient;
    private readonly IAuthState _authState;
    private readonly TimeProvider _timeProvider;

    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private int _subscribers;
    private TimeSpan _interval = BaseInterval;
    private IReadOnlyList<EcommerceOrderDto> _snapshot = [];
    private bool _disposed;

    public PendingOrdersPoller(IApiClient apiClient, IAuthState authState, TimeProvider timeProvider)
    {
        _apiClient = apiClient;
        _authState = authState;
        _timeProvider = timeProvider;
        _authState.OnChange += OnAuthChanged;
    }

    public event Action? OrdersChanged;

    public Task<IReadOnlyList<EcommerceOrderDto>> GetPendingAsync()
    {
        lock (_gate)
        {
            return Task.FromResult(_snapshot);
        }
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _subscribers++;
            EnsureLoopLocked();
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_disposed) return;
            if (_subscribers > 0) _subscribers--;
            if (_subscribers == 0) StopLoopLocked();
        }
    }

    public async Task<bool> RefreshAsync()
    {
        if (!_authState.IsAuthenticated) return false;
        return await PollOnceAsync();
    }

    public async ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _authState.OnChange -= OnAuthChanged;
            StopLoopLocked();
        }

        Task? loop;
        lock (_gate)
        {
            loop = _loop;
        }
        if (loop != null)
        {
            try
            {
                await loop;
            }
            catch
            {
                // the loop swallows its own exceptions; nothing to surface
            }
        }

        lock (_gate)
        {
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void OnAuthChanged()
    {
        bool resume;
        lock (_gate)
        {
            if (_disposed) return;
            resume = _authState.IsAuthenticated;
            if (resume)
            {
                EnsureLoopLocked();
            }
            else
            {
                StopLoopLocked();
            }
        }

        if (resume)
        {
            _ = RefreshAsync();
        }
    }

    private void EnsureLoopLocked()
    {
        if (_cts != null || !_authState.IsAuthenticated || _subscribers <= 0) return;

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _loop = RunLoopAsync(token);
    }

    private void StopLoopLocked()
    {
        if (_cts == null) return;

        _cts.Cancel();
        _cts = null;
        _interval = BaseInterval;
    }

    private async Task RunLoopAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(_interval, _timeProvider, token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (!_authState.IsAuthenticated || _subscribers <= 0)
                {
                    break;
                }

                var ok = await PollOnceAsync();
                if (token.IsCancellationRequested)
                {
                    break;
                }

                _interval = ok ? BaseInterval : NextBackoff(_interval);
            }
        }
        finally
        {
            lock (_gate)
            {
                if (_cts != null && _cts.Token == token)
                {
                    _cts = null;
                    _loop = null;
                    _interval = BaseInterval;
                }
            }
        }
    }

    private async Task<bool> PollOnceAsync()
    {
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
                    StopLoopLocked();
                }
            }

            return false;
        }
    }

    private static bool IsUnauthorized(Exception ex) =>
        ex is InvalidOperationException { InnerException: HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } };

    private static TimeSpan NextBackoff(TimeSpan current)
    {
        var next = current * 2;
        return next > MaxInterval ? MaxInterval : next;
    }
}
