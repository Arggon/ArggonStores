using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Services.Abstractions;




public interface IStoreSettingsService
{

    Task<QueryResult<StoreSettingsDto>> GetSettingsAsync(CancellationToken ct = default);

    Task<StoreSettingsDto> UpdateSettingsAsync(UpdateStoreSettingsRequest request, CancellationToken ct = default);

    Task<MercadoPagoOAuthAuthorizationUrlDto> GetMercadoPagoAuthorizationUrlAsync(CancellationToken ct = default);
}
