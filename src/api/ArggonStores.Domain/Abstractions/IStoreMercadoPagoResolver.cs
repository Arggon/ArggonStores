namespace ArggonStores.Domain.Abstractions;






public interface IStoreMercadoPagoResolver
{
    Task<StoreMercadoPagoCredentials?> ResolveAsync(Guid storeId, CancellationToken cancellationToken = default);
}


public record StoreMercadoPagoCredentials
{
    public string AccessToken { get; init; } = string.Empty;
    public string PublicKey { get; init; } = string.Empty;
    public string WebhookSecret { get; init; } = string.Empty;
    public string Mode { get; init; } = "sandbox";
    public string SellerEmail { get; init; } = string.Empty;
    public string? CollectorId { get; init; }
    public string? UserId { get; init; }
}
