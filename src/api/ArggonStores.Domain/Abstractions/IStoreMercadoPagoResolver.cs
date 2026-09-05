namespace ArggonStores.Domain.Abstractions;

/// <summary>
/// Resolves a store's MercadoPago credentials for runtime use.
/// Returns <see langword="null"/> when the store has no configured credentials
/// (the store behaves as MercadoPago disabled).
/// </summary>
public interface IStoreMercadoPagoResolver
{
    Task<StoreMercadoPagoCredentials?> ResolveAsync(Guid storeId, CancellationToken cancellationToken = default);
}

/// <summary>Decrypted per-store MercadoPago credentials for a single request.</summary>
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
