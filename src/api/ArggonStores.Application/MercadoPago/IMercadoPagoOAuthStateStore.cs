namespace ArggonStores.Application.MercadoPago;









public interface IMercadoPagoOAuthStateStore
{

    static readonly TimeSpan TicketLifetime = TimeSpan.FromSeconds(60);


    static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);


    const int MaxIssuesPerWindow = 10;

    static readonly TimeSpan IssueWindow = TimeSpan.FromMinutes(15);







    Task<string?> IssueTicketAsync(Guid storeId, Guid userId, CancellationToken cancellationToken = default);







    Task<MercadoPagoOAuthStateIssue?> StartAsync(Guid storeId, string? ticket, CancellationToken cancellationToken = default);













    Task<MercadoPagoOAuthStateGrant?> ConsumeAsync(string? state, Func<Guid, string?> browserNonceForStore, CancellationToken cancellationToken = default);


    Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default);
}

public sealed record MercadoPagoOAuthStateIssue(Guid StoreId, Guid UserId, string State, string BrowserNonce);

public sealed record MercadoPagoOAuthStateGrant(Guid StoreId, Guid UserId);
