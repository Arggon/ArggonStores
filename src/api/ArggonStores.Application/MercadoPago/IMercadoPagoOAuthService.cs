using ArggonStores.Shared.Store;
using ErrorOr;

namespace ArggonStores.Application.MercadoPago;






public interface IMercadoPagoOAuthService
{




    Task<ErrorOr<MercadoPagoOAuthAuthorizationUrlDto>> GetAuthorizationUrlAsync(
        Guid storeId,
        string state,
        CancellationToken cancellationToken = default);






    Task<ErrorOr<Success>> HandleAuthorizationCallbackAsync(
        Guid storeId,
        string authorizationCode,
        CancellationToken cancellationToken = default);






    Task<MercadoPagoOAuthRefreshResult> RefreshStoreCredentialsAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);
}


public record MercadoPagoOAuthRefreshResult(
    bool Refreshed,
    bool RequiresReAuthorization,
    string? Error = null);
