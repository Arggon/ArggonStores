using ArggonStores.Shared.Store;
using ErrorOr;

namespace ArggonStores.Application.MercadoPago;

/// <summary>
/// Drives the marketplace OAuth onboarding flow (design D2): builds the seller
/// authorization URL, exchanges the authorization code for per-store
/// credentials, and rotates OAuth tokens before they expire.
/// </summary>
public interface IMercadoPagoOAuthService
{
    /// <summary>
    /// Builds the MercadoPago seller authorization URL for a store so a Manager
    /// can link the seller account via the marketplace OAuth flow.
    /// </summary>
    Task<ErrorOr<MercadoPagoOAuthAuthorizationUrlDto>> GetAuthorizationUrlAsync(
        Guid storeId,
        string state,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Exchanges the authorization code returned by MercadoPago for the store's
    /// OAuth credential and persists the resulting AccessToken, RefreshToken,
    /// PublicKey and UserId/CollectorId (encrypted) for the store.
    /// </summary>
    Task<ErrorOr<Success>> HandleAuthorizationCallbackAsync(
        Guid storeId,
        string authorizationCode,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Refreshes a store's OAuth access/refresh tokens via the stored refresh
    /// token, single-flight per store (row lock), persisting the rotated tokens
    /// atomically.
    /// </summary>
    Task<MercadoPagoOAuthRefreshResult> RefreshStoreCredentialsAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);
}

/// <summary>Outcome of a background OAuth token rotation for a store.</summary>
public record MercadoPagoOAuthRefreshResult(
    bool Refreshed,
    bool RequiresReAuthorization,
    string? Error = null);
