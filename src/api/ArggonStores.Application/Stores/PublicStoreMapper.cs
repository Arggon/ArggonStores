using ArggonStores.Domain.Configuration;
using ArggonStores.Shared.Store;

namespace ArggonStores.Application.Stores;

/// <summary>
/// Canonical Store → <see cref="PublicStoreDto"/> mapping (task-issue-70).
/// Keeping it here gives new public fields a single place to be mapped, next
/// to <see cref="StoreService.MapToDto"/> — the class of drift fixed in issue
/// #275 (<c>FooterMessage</c> was mapped in neither site). Takes
/// <see cref="StoreDto"/> because that is what <see cref="IStoreService"/>
/// returns to the API boundary.
/// </summary>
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
            // Trim here as well (task-issue-75): the validator requires non-empty
            // after trim, so normalization at the payload boundary keeps the public
            // values clean regardless of surrounding whitespace in configuration.
            CurrencySymbol = posSettings.CurrencySymbol.Trim(),
            CurrencyCode = posSettings.CurrencyCode.Trim(),
            // Commerce capability flags (spec store-commerce-capabilities-140).
            // When the store has no settings row the DTO defaults keep both on.
            // MercadoPago mirrors the resolver's own criterion: the per-store
            // switch ON plus a usable access token (the global rollback fallback
            // is not duplicated here — a store that never opted in to per-store
            // credentials reports disabled and the storefront hides pay-now,
            // while the payment-preference endpoint keeps the final say).
            DeliveryEnabled = storeSettings?.DeliveryEnabled ?? true,
            MercadoPagoEnabled = storeSettings is not null
                && storeSettings.MercadoPagoEnabled == true
                && storeSettings.MercadoPagoConfigured
        };
    }
}
