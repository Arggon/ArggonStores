using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;












public class OrdersHubClient : IOrdersHubClient, IAsyncDisposable
{
    private const int MaxInitialConnectAttempts = 5;
    private static readonly TimeSpan MaxReconnectDelay = TimeSpan.FromSeconds(30);

    private readonly IAuthState _authState;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<string, HubConnection> _connectionFactory;

    private readonly object _stateGate = new();
    private HubConnectionState _state = HubConnectionState.Disconnected;
    private HubConnection? _connection;
    private int _startLoopActive;
    private CancellationTokenSource? _startCts;
    private bool _disposed;

    public OrdersHubClient(IAuthState authState)
        : this(authState, Task.Delay, hubUrl => BuildConnection(authState, hubUrl))
    {
    }


    internal OrdersHubClient(
        IAuthState authState,
        Func<TimeSpan, CancellationToken, Task> delay,
        Func<string, HubConnection> connectionFactory)
    {
        _authState = authState;
        _delay = delay;
        _connectionFactory = connectionFactory;
    }

    public event Action<Guid, string>? OrderChanged;
    public event Action? Reconnected;
    public event Action? StateChanged;

    public HubConnectionState State
    {
        get { lock (_stateGate) return _state; }
    }

    public async Task StartAsync(string hubUrl, CancellationToken ct = default)
    {
        if (_connection == null)
        {
            _connection = _connectionFactory(hubUrl);

            _connection.On<Guid, string>("OrderChanged", (orderId, status) => OrderChanged?.Invoke(orderId, status));

            _connection.Reconnected += OnConnectionReconnected;
            _connection.Reconnecting += OnConnectionReconnecting;
            _connection.Closed += OnConnectionClosed;
        }



        if (Interlocked.CompareExchange(ref _startLoopActive, 1, 0) != 0)
        {
            return;
        }

        var initialCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _startCts = initialCts;
        try
        {
            var attempt = 0;
            while (true)
            {
                attempt++;
                TransitionTo(HubConnectionState.Connecting);
                try
                {
                    await _connection.StartAsync(initialCts.Token);
                    TransitionTo(HubConnectionState.Connected);
                    return;
                }
                catch (Exception ex)
                    when (attempt < MaxInitialConnectAttempts
                        && !initialCts.IsCancellationRequested
                        && ex is not OperationCanceledException)
                {



                    TransitionTo(HubConnectionState.Reconnecting);
                    await _delay(InitialRetryDelay(attempt), initialCts.Token);
                }
            }
        }
        catch (OperationCanceledException) when (initialCts.IsCancellationRequested || ct.IsCancellationRequested)
        {


            TransitionTo(HubConnectionState.Disconnected);
        }
        catch (Exception)
        {
            TransitionTo(HubConnectionState.Disconnected);
            throw;
        }
        finally
        {


            if (ReferenceEquals(_startCts, initialCts))
            {
                _startCts = null;
            }

            Interlocked.Exchange(ref _startLoopActive, 0);
        }
    }

    public async Task StopAsync(CancellationToken ct = default)
    {




        Volatile.Read(ref _startCts)?.Cancel();

        if (_connection != null)
        {
            await _connection.StopAsync(ct);
        }

        TransitionTo(HubConnectionState.Disconnected);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        Volatile.Read(ref _startCts)?.Cancel();

        if (_connection != null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
    }



    private static TimeSpan InitialRetryDelay(int failedAttempt)
    {
        var delayMs = Math.Min(1000 * Math.Pow(2, failedAttempt - 1), MaxReconnectDelay.TotalMilliseconds);
        return TimeSpan.FromMilliseconds(delayMs);
    }

    private static HubConnection BuildConnection(IAuthState authState, string hubUrl)
    {







        return new HubConnectionBuilder()
            .WithUrl(hubUrl, HttpTransportType.ServerSentEvents | HttpTransportType.LongPolling, options =>
            {
                options.AccessTokenProvider = () => Task.FromResult(authState.AccessToken);
            })
            .WithAutomaticReconnect(new ExponentialBackoffRetryPolicy())
            .Build();
    }

    private Task OnConnectionReconnected(string? _)
    {
        TransitionTo(HubConnectionState.Connected);
        Reconnected?.Invoke();
        return Task.CompletedTask;
    }

    private Task OnConnectionReconnecting(Exception? _)
    {
        TransitionTo(HubConnectionState.Reconnecting);
        return Task.CompletedTask;
    }

    private Task OnConnectionClosed(Exception? _)
    {

        TransitionTo(HubConnectionState.Disconnected);
        return Task.CompletedTask;
    }

    private void TransitionTo(HubConnectionState state)
    {
        Action? handlers;
        lock (_stateGate)
        {
            if (_state == state || _disposed) return;
            _state = state;
            handlers = StateChanged;
        }


        handlers?.Invoke();
    }

    private sealed class ExponentialBackoffRetryPolicy : IRetryPolicy
    {
        private const int MaxAttempts = 10;

        public TimeSpan? NextRetryDelay(RetryContext retryContext)
        {
            if (retryContext.PreviousRetryCount >= MaxAttempts) return null;

            var delayMs = Math.Min(1000 * Math.Pow(2, retryContext.PreviousRetryCount), MaxReconnectDelay.TotalMilliseconds);
            return TimeSpan.FromMilliseconds(delayMs);
        }
    }
}
