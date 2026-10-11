using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// SignalR client for the storefront orders hub. Builds and owns a <see cref="HubConnection"/>
/// with automatic exponential-backoff reconnection and Bearer token injection.
/// <para>
/// <c>WithAutomaticReconnect</c> only covers the loss of an ESTABLISHED connection — the
/// first <see cref="HubConnection.StartAsync"/> is retried here with bounded exponential
/// backoff (task-signalr-initial-connect-retry). Every transition is surfaced through
/// <see cref="IOrdersHubClient.StateChanged"/> so the orders UI can show whether live
/// updates are flowing.
/// </para>
/// </summary>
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

    // Test seams: a fake delay (no real backoff waits) and a fake HubConnection factory.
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

        // Single-flight guard: while a start (initial retry loop or established
        // connection) is active, further subscriber/auth events are no-ops.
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
                    // The first connection is NOT covered by WithAutomaticReconnect:
                    // retry here with bounded exponential backoff, then give up and
                    // surface Disconnected (the next subscriber/auth event retries).
                    TransitionTo(HubConnectionState.Reconnecting);
                    await _delay(InitialRetryDelay(attempt), initialCts.Token);
                }
            }
        }
        catch (OperationCanceledException) when (initialCts.IsCancellationRequested || ct.IsCancellationRequested)
        {
            // StopAsync/logout canceled the retry loop mid-flight: a deliberate stop,
            // not an error — surface Disconnected and return quietly.
            TransitionTo(HubConnectionState.Disconnected);
        }
        catch (Exception)
        {
            TransitionTo(HubConnectionState.Disconnected);
            throw;
        }
        finally
        {
            // Only clear the slot when we still own it: StopAsync may have cancelled
            // (and is handed) this CTS, or a newer start loop may have replaced it.
            if (ReferenceEquals(_startCts, initialCts))
            {
                _startCts = null;
            }

            Interlocked.Exchange(ref _startLoopActive, 0);
        }
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        // Cancel an in-flight initial-connect retry loop first: StopAsync during the
        // bounded retry must not leave attempts running in the background. The CTS is
        // deliberately not disposed here (the loop may still observe its token);
        // completed/cancelled linked CTS are reclaimed by the GC.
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

    /// <summary>Bounded exponential backoff after the <paramref name="failedAttempt"/>-th
    /// initial-connect failure: 1s, 2s, 4s, 8s, capped at the reconnect policy's maximum.</summary>
    private static TimeSpan InitialRetryDelay(int failedAttempt)
    {
        var delayMs = Math.Min(1000 * Math.Pow(2, failedAttempt - 1), MaxReconnectDelay.TotalMilliseconds);
        return TimeSpan.FromMilliseconds(delayMs);
    }

    private static HubConnection BuildConnection(IAuthState authState, string hubUrl)
    {
        // WebSockets are excluded deliberately (bug-firefox-pos-boot-killed-by-wasm-
        // websocket-assert-err18): the WASM WebSocket transport runs through the
        // mono-wasm ws interop, which asserts "ERR18: expected ws instance" on
        // Firefox and aborts the whole .NET runtime — the POS dies at boot before
        // any page renders (an assert is an uncatchable runtime exit). SSE keeps
        // the same server-push semantics for the orders feed on every browser;
        // long-polling is the negotiated fallback.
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
        // Covers a normal stop, a reconnect policy giving up, and any fatal close.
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

        // Raise outside the lock so handlers may call back into this instance.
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
