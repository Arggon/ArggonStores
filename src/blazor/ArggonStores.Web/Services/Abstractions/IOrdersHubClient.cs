using Microsoft.AspNetCore.SignalR.Client;

namespace ArggonStores.Web.Services.Abstractions;





public interface IOrdersHubClient
{

    event Action<Guid, string>? OrderChanged;


    event Action? Reconnected;







    event Action? StateChanged;


    HubConnectionState State { get; }







    Task StartAsync(string hubUrl, CancellationToken ct = default);


    Task StopAsync(CancellationToken ct = default);
}
