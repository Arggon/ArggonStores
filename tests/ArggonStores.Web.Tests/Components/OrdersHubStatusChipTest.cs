using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Connection-state chip on the orders surface (task-signalr-initial-connect-retry):
/// labels per state, live re-render on StateChanged, and subscribe/unsubscribe lifecycle.
/// </summary>
public class OrdersHubStatusChipTest : BunitContext
{
    private readonly Mock<IOrdersHubClient> _hub = new();

    public OrdersHubStatusChipTest() => Services.AddSingleton(_hub.Object);

    [Theory]
    [InlineData(HubConnectionState.Connected, "En vivo")]
    [InlineData(HubConnectionState.Connecting, "Reconectando")]
    [InlineData(HubConnectionState.Reconnecting, "Reconectando")]
    [InlineData(HubConnectionState.Disconnected, "Sin conexión")]
    public void Renders_Label_ForEachConnectionState(HubConnectionState state, string expectedLabel)
    {
        _hub.SetupGet(h => h.State).Returns(state);

        var cut = Render<OrdersHubStatusChip>();

        Assert.Contains(expectedLabel, cut.Markup);
        Assert.Equal(state.ToString(), cut.Find("#orders-hub-status").GetAttribute("data-state"));
    }

    [Fact]
    public void StateChanged_ReRenders_WithCurrentState()
    {
        _hub.SetupGet(h => h.State).Returns(HubConnectionState.Connected);
        var cut = Render<OrdersHubStatusChip>();
        Assert.Contains("En vivo", cut.Markup);

        _hub.SetupGet(h => h.State).Returns(HubConnectionState.Reconnecting);
        _hub.Raise(h => h.StateChanged += null);

        cut.WaitForAssertion(() => Assert.Contains("Reconectando", cut.Markup));
        Assert.DoesNotContain("En vivo", cut.Markup);
    }

    [Fact]
    public void Chip_IsPoliteLiveRegion()
    {
        _hub.SetupGet(h => h.State).Returns(HubConnectionState.Connected);

        var cut = Render<OrdersHubStatusChip>();

        var chip = cut.Find("#orders-hub-status");
        Assert.Equal("status", chip.GetAttribute("role"));
        Assert.Equal("polite", chip.GetAttribute("aria-live"));
    }

    [Fact]
    public async Task SubscribesOnInit_AndUnsubscribesExactlyOnceOnDispose()
    {
        _hub.SetupGet(h => h.State).Returns(HubConnectionState.Disconnected);

        Render<OrdersHubStatusChip>();

        _hub.VerifyAdd(h => h.StateChanged += It.IsAny<Action>(), Times.Once);

        await DisposeComponentsAsync();

        _hub.VerifyRemove(h => h.StateChanged -= It.IsAny<Action>(), Times.Once);
    }

    // Spec blazor-component-disposal-013: after removal the component must not
    // react to further state changes. With the subscription gone, raising the
    // event must be a silent no-op — a stale handler would attempt a re-render
    // on a disposed component and throw here.
    [Fact]
    public async Task AfterDispose_DoesNotReact_OnStateChanged()
    {
        _hub.SetupGet(h => h.State).Returns(HubConnectionState.Connected);
        Render<OrdersHubStatusChip>();
        await DisposeComponentsAsync();

        var exception = Record.Exception(() => _hub.Raise(h => h.StateChanged += null));

        Assert.Null(exception);
    }
}
