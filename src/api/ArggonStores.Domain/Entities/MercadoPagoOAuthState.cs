namespace ArggonStores.Domain.Entities;

/// <summary>
/// Server-side record of one MercadoPago OAuth link flow started by a Manager
/// (Security #724). Only SHA-256 hashes of random values are stored.
/// <list type="number">
/// <item>The authenticated authorize call creates the row with a one-time
/// <see cref="TicketHash"/> that expires quickly (<see cref="ExpiresAt"/> is the ticket TTL).</item>
/// <item>The browser navigates top-level to the API's <c>oauth/start?ticket=</c>, which redeems
/// the ticket exactly once (<see cref="StartedAt"/>), stores <see cref="StateHash"/> and
/// <see cref="BrowserNonceHash"/>, extends <see cref="ExpiresAt"/> to the state lifetime, and
/// sets the nonce as a first-party <c>__Host-</c> cookie.</item>
/// <item>The anonymous MercadoPago callback consumes the state once (<see cref="ConsumedAt"/>)
/// and only in the browser that holds the nonce cookie.</item>
/// </list>
/// </summary>
public class MercadoPagoOAuthState
{
    public Guid Id { get; set; }
    public string TicketHash { get; set; } = string.Empty;
    public string? StateHash { get; set; }
    public string? BrowserNonceHash { get; set; }
    public Guid StoreId { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? ConsumedAt { get; set; }
}
