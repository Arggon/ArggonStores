namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Service contract for BroadcastChannel cross-tab messaging. The concrete implementation also exposes
/// <c>OnChannelMessage</c> as a <c>[JSInvokable]</c> method for JS interop callbacks.
/// </summary>
public interface IBroadcastChannelService : IAsyncDisposable
{
    /// <summary>Fires when a message is received from another browser tab via the BroadcastChannel API.</summary>
    event Action<string>? OnMessage;

    /// <summary>Initializes the BroadcastChannel connection and starts listening for messages.</summary>
    Task InitializeAsync();
    /// <summary>Posts a message of the specified type to all other tabs subscribed to the channel.</summary>
    Task PostMessageAsync(string type);
}
