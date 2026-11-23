namespace ArggonStores.Domain.Entities;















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
