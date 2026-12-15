using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Store;

namespace ArggonStores.Application.Stores;

public static class PublicStoreMapper
{
    public static PublicStoreDto ToPublicStoreDto(
        StoreDto store,
        PosSettings posSettings,
        StoreSettingsDto? storeSettings = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(posSettings);

        return new PublicStoreDto
        {
            Id = store.Id,
            Name = store.Name,
            Address = store.Address,
            Phone = store.Phone,
            Email = store.Email,
            Hours = store.Hours,
            FooterMessage = store.FooterMessage,
            LogoUrl = store.LogoUrl,
            Latitude = store.Latitude,
            Longitude = store.Longitude,
            Subdomain = store.Subdomain,
            LegalName = string.IsNullOrWhiteSpace(store.LegalName) ? null : store.LegalName.Trim(),
            Cuit = string.IsNullOrWhiteSpace(store.Cuit) ? null : store.Cuit.Trim(),
            CurrencySymbol = posSettings.CurrencySymbol.Trim(),
            CurrencyCode = posSettings.CurrencyCode.Trim(),
            DeliveryEnabled = storeSettings?.DeliveryEnabled ?? true,
            MercadoPagoEnabled = storeSettings is null
                || (storeSettings.MercadoPagoEnabled == true && storeSettings.MercadoPagoConfigured)
        };
    }

    public static PublicStoreDto ToPublicStoreDto(
        FederatedStore store,
        PosSettings posSettings)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(posSettings);

        return new PublicStoreDto
        {
            Id = store.Id,
            Name = store.StoreName,
            Address = store.Address,
            Phone = store.Phone,
            Email = store.Email,
            Hours = store.Hours,
            LogoUrl = store.LogoUrl,
            Latitude = store.Latitude,
            Longitude = store.Longitude,
            Subdomain = store.Subdomain,
            Cuit = string.IsNullOrWhiteSpace(store.Cuit) ? null : store.Cuit.Trim(),
            CurrencySymbol = posSettings.CurrencySymbol.Trim(),
            CurrencyCode = posSettings.CurrencyCode.Trim(),
            IsFederated = true,
            ExternalStorefrontUrl = store.PublicStorefrontUrl
        };
    }
}
