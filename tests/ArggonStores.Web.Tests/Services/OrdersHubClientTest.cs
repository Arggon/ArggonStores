using System.Net;
using System.Reflection;
using ArggonStores.Web.Tests.Common;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.SignalR.Protocol;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Initial-connect retry and connection-state surface of the orders hub client
/// (task-signalr-initial-connect-retry). <c>HubConnection.StartAsync</c>/<c>StopAsync</c>
/// are virtual, so a Moq mock stands in for the connection; the injected delay seam
/// removes the real backoff waits while still recording their durations. The hub's
/// <c>Closed</c>/<c>Reconnecting</c>/<c>Reconnected</c> events are field-like, so tests
/// fire them through their backing fields instead of Moq's Raise.
/// </summary>
public class OrdersHubClientTest
{
    private const string HubUrl = "http://localhost/hubs/orders";
    private const int MaxInitialConnectAttempts = 5;

    private readonly Mock<IAuthState> _auth = new();
    private readonly List<TimeSpan> _delays = [];
    private readonly List<HubConnectionState> _states = [];

    private readonly Mock<HubConnection> _connection = CreateConnectionMock();

    private OrdersHubClient CreateClient()
    {
        var client = new OrdersHubClient(
            _auth.Object,
            (delay, _) => { _delays.Add(delay); return Task.CompletedTask; },
            _ => _connection.Object);
        client.StateChanged += () => _states.Add(client.State);
        return client;
    }

    private static Mock<HubConnection> CreateConnectionMock() => new(
        new Mock<IConnectionFactory>().Object,
        new Mock<IHubProtocol>().Object,
        new Mock<EndPoint>().Object,
        new Mock<IServiceProvider>().Object,
        NullLoggerFactory.Instance);

    private void SetupStartFailing(int failures)
    {
        var setup = _connection.SetupSequence(c => c.StartAsync(It.IsAny<CancellationToken>()));
        for (var i = 0; i < failures; i++)
        {
            setup.ThrowsAsync(new HttpRequestException("connection refused"));
        }

        setup.Returns(Task.CompletedTask);
    }

    private void SetupStartHanging() =>
        _connection
            .Setup(c => c.StartAsync(It.IsAny<CancellationToken>()))
            .Returns((CancellationToken ct) => Task.Delay(Timeout.InfiniteTimeSpan, ct));

    private void RaiseHubEvent(string eventName, params object?[] args)
    {
        var field = typeof(HubConnection).GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"Backing field for event '{eventName}' not found");
        (field.GetValue(_connection.Object) as MulticastDelegate)?.DynamicInvoke(args);
    }

    private int StartInvocationCount() =>
        _connection.Invocations.Count(i => i.Method.Name == nameof(HubConnection.StartAsync));

    private Task WaitForStartInvocations(int count, string description) =>
        WaitUntil.WaitUntilAsync(() => StartInvocationCount() == count, description: description);

    [Fact]
    public async Task StartAsync_InitialConnectFails_RetriesWithBoundedBackoff_ThenSurfacesDisconnected()
    {
        await using var client = CreateClient();
        SetupStartFailing(MaxInitialConnectAttempts);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.StartAsync(HubUrl));

        _connection.Verify(c => c.StartAsync(It.IsAny<CancellationToken>()), Times.Exactly(MaxInitialConnectAttempts));
        // Bounded exponential backoff between attempts: 1s, 2s, 4s, 8s (none after the last).
        Assert.Equal(
        [
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(4),
            TimeSpan.FromSeconds(8),
        ], _delays);
        Assert.Equal(HubConnectionState.Disconnected, client.State);
        Assert.Equal(HubConnectionState.Disconnected, _states[^1]);
    }

    [Fact]
    public async Task StartAsync_SucceedsAfterRetries_SurfacesConnected()
    {
        await using var client = CreateClient();
        SetupStartFailing(2); // two failures, then the third attempt succeeds
        Assert.Equal(HubConnectionState.Disconnected, client.State);

        await client.StartAsync(HubUrl);

        _connection.Verify(c => c.StartAsync(It.IsAny<CancellationToken>()), Times.Exactly(3));
        Assert.Equal(
            [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)],
            _delays);
        Assert.Equal(HubConnectionState.Connected, client.State);
        Assert.Equal(HubConnectionState.Connected, _states[^1]);
        Assert.Contains(HubConnectionState.Connecting, _states);
        Assert.Contains(HubConnectionState.Reconnecting, _states);
    }

    [Fact]
    public async Task HubEvents_SurfaceStateTransitions_AndRaiseReconnected()
    {
        await using var client = CreateClient();
        SetupStartFailing(0); // first attempt succeeds
        var reconnected = 0;
        client.Reconnected += () => reconnected++;
        await client.StartAsync(HubUrl);
        Assert.Equal(HubConnectionState.Connected, client.State);

        RaiseHubEvent("Reconnecting", (Exception?)null);
        Assert.Equal(HubConnectionState.Reconnecting, client.State);

        RaiseHubEvent("Reconnected", (string?)null);
        Assert.Equal(HubConnectionState.Connected, client.State);
        Assert.Equal(1, reconnected);

        RaiseHubEvent("Closed", (Exception?)null);
        Assert.Equal(HubConnectionState.Disconnected, client.State);
    }

    [Fact]
    public async Task StartAsync_AfterClosedByReconnectGiveUp_RunsInitialRetryLoopAgain()
    {
        await using var client = CreateClient();
        SetupStartFailing(0);
        await client.StartAsync(HubUrl);

        // Established-connection reconnect policy exhausts itself and closes.
        RaiseHubEvent("Closed", (Exception?)null);
        Assert.Equal(HubConnectionState.Disconnected, client.State);

        // The next start goes through the bounded initial retry loop again.
        _connection.Setup(c => c.StartAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("down"));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.StartAsync(HubUrl));

        _connection.Verify(
            c => c.StartAsync(It.IsAny<CancellationToken>()),
            Times.Exactly(1 + MaxInitialConnectAttempts));
        Assert.Equal(HubConnectionState.Disconnected, client.State);
    }

    [Fact]
    public async Task StopAsync_CancelsInFlightRetryLoop_QuietlySurfacesDisconnected()
    {
        await using var client = CreateClient();
        SetupStartHanging();

        var start = client.StartAsync(HubUrl);
        await WaitForStartInvocations(1, "first connect attempt started");

        await client.StopAsync();

        await WaitUntil.WaitUntilAsync(() => start.IsCompleted, description: "retry loop finished after stop");
        await start; // a deliberate stop must not surface as an error
        Assert.Equal(HubConnectionState.Disconnected, client.State);
        _connection.Verify(c => c.StartAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task StartAsync_WhileRetryLoopInFlight_IsNoOp()
    {
        await using var client = CreateClient();
        SetupStartHanging();

        var first = client.StartAsync(HubUrl);
        await WaitForStartInvocations(1, "first connect attempt started");

        await client.StartAsync(HubUrl); // must not start a second loop

        _connection.Verify(c => c.StartAsync(It.IsAny<CancellationToken>()), Times.Once);

        await client.StopAsync();
        await WaitUntil.WaitUntilAsync(() => first.IsCompleted, description: "loop finished after stop");
        await first;
    }

    [Fact]
    public async Task StopAsync_WhenNeverStarted_SurfacesDisconnected_WithoutStarting()
    {
        await using var client = CreateClient();

        await client.StopAsync();

        Assert.Equal(HubConnectionState.Disconnected, client.State);
        _connection.Verify(c => c.StartAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
