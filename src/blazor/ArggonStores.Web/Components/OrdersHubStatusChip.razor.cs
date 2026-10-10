using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components;

/// <summary>
/// Small non-blocking status chip for the orders hub connection state
/// (task-signalr-initial-connect-retry): En vivo while push updates flow,
/// Reconectando during the initial-connect retry loop or an automatic reconnect,
/// Sin conexión when the hub is unreachable. Subscribes in init, unsubscribes
/// exactly once on dispose (spec blazor-component-disposal-013).
/// </summary>
public partial class OrdersHubStatusChip : IDisposable
{
    [Inject]
    private IOrdersHubClient HubClient { get; set; } = default!;

    private HubConnectionState _state = HubConnectionState.Disconnected;

    protected override void OnInitialized()
    {
        _state = HubClient.State;
        HubClient.StateChanged += OnStateChanged;
    }

    private void OnStateChanged()
    {
        _state = HubClient.State;
        InvokeAsync(StateHasChanged);
    }

    private string Label => _state switch
    {
        HubConnectionState.Connected => "En vivo",
        HubConnectionState.Connecting or HubConnectionState.Reconnecting => "Reconectando",
        _ => "Sin conexión",
    };

    private string Tooltip => _state switch
    {
        HubConnectionState.Connected => "Actualizaciones de pedidos en vivo activas",
        HubConnectionState.Connecting or HubConnectionState.Reconnecting
            => "Reconectando con el servidor — las actualizaciones pueden demorar",
        _ => "Sin conexión con el servidor — las actualizaciones en vivo están pausadas",
    };

    private string TextClass => _state switch
    {
        HubConnectionState.Connected => "text-green-500",
        HubConnectionState.Connecting or HubConnectionState.Reconnecting => "text-warning-container",
        _ => "text-error",
    };

    private string DotClass => _state switch
    {
        HubConnectionState.Connected => "bg-green-500",
        HubConnectionState.Connecting or HubConnectionState.Reconnecting => "bg-warning-container",
        _ => "bg-error",
    };

    private bool IsRetrying =>
        _state is HubConnectionState.Connecting or HubConnectionState.Reconnecting;

    public void Dispose()
    {
        HubClient.StateChanged -= OnStateChanged;
    }
}
