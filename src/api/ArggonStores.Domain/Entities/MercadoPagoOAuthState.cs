namespace ArggonStores.Domain.Entities;

/// <summary>
/// Server-side record of a MercadoPago OAuth <c>state</c> issued to a Manager
/// (Security #724). Only the SHA-256 hash of the random state value is stored; the
/// row binds the state to the initiating store and user, expires, and is consumed
/// exactly once by the anonymous OAuth callback. <see cref="BrowserNonceHash"/> is the
/// SHA-256 hash of the random nonce set as a <c>__Host-</c> cookie on the browser that
/// started the flow, so the callback only succeeds in that same browser (#724 login CSRF).
/// </summary>
public class MercadoPagoOAuthState
{
    public Guid Id { get; set; }
    public string StateHash { get; set; } = string.Empty;
    public string BrowserNonceHash { get; set; } = string.Empty;
    public Guid StoreId { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? ConsumedAt { get; set; }
}
