using Microsoft.AspNetCore.SignalR.Client;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// SignalR client for the storefront orders hub. Builds and owns a <see cref="HubConnection"/>
/// with automatic exponential-backoff reconnection and Bearer token injection.
/// </summary>
public class OrdersHubClient : IOrdersHubClient, IAsyncDisposable
{
    private static readonly TimeSpan MaxReconnectDelay = TimeSpan.FromSeconds(30);

    private readonly IAuthState _authState;
    private HubConnection? _connection;
    private bool _disposed;

    public OrdersHubClient(IAuthState authState)
    {
        _authState = authState;
    }

    public event Action<Guid, string>? OrderChanged;
    public event Action? Reconnected;

    public async Task StartAsync(string hubUrl, CancellationToken ct = default)
    {
        if (_connection == null)
        {
            _connection = new HubConnectionBuilder()
                .WithUrl(hubUrl, options =>
                {
                    options.AccessTokenProvider = () => Task.FromResult(_authState.AccessToken);
                })
                .WithAutomaticReconnect(new ExponentialBackoffRetryPolicy())
                .Build();

            _connection.On<Guid, string>("OrderChanged", (orderId, status) => OrderChanged?.Invoke(orderId, status));

            _connection.Reconnected += _ =>
            {
                Reconnected?.Invoke();
                return Task.CompletedTask;
            };
        }

        await _connection.StartAsync(ct);
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        if (_connection != null)
        {
            await _connection.StopAsync(ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        if (_connection != null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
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
