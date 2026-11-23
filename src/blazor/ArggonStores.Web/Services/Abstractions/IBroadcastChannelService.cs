namespace ArggonStores.Web.Services.Abstractions;





public interface IBroadcastChannelService : IAsyncDisposable
{

    event Action<string>? OnMessage;


    Task InitializeAsync();

    Task PostMessageAsync(string type);
}
