using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for store settings management, including Mercado Pago OAuth.
/// </summary>
public interface IStoreSettingsService
{
    /// <summary>Gets the settings for the current store.</summary>
    Task<QueryResult<StoreSettingsDto>> GetSettingsAsync(CancellationToken ct = default);
    /// <summary>Updates the settings for the current store.</summary>
    Task<StoreSettingsDto> UpdateSettingsAsync(UpdateStoreSettingsRequest request, CancellationToken ct = default);
    /// <summary>Gets the Mercado Pago OAuth authorization URL for the current store.</summary>
    Task<MercadoPagoOAuthAuthorizationUrlDto> GetMercadoPagoAuthorizationUrlAsync(CancellationToken ct = default);
}
