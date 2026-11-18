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
            // Merchant legal identification for buyers (Ley 24.240 art. 4). Values are
            // the store's own fiscal profile; absent ones stay null (UI degrades to the
            // store name) — never invent or default them here.
            LegalName = string.IsNullOrWhiteSpace(store.LegalName) ? null : store.LegalName.Trim(),
            Cuit = string.IsNullOrWhiteSpace(store.Cuit) ? null : store.Cuit.Trim(),
            // Trim here as well (task-issue-75): the validator requires non-empty
            // after trim, so normalization at the payload boundary keeps the public
            // values clean regardless of surrounding whitespace in configuration.
            CurrencySymbol = posSettings.CurrencySymbol.Trim(),
            CurrencyCode = posSettings.CurrencyCode.Trim(),
            // Commerce capability flags (spec store-commerce-capabilities-140).
            // When the store has no settings row both capabilities stay enabled —
            // a missing row is operationally identical to "never toggled", and a
            // MercadoPago-less store rides the platform rollback fallback exactly
            // as today. With a row, MercadoPago mirrors the resolver's own
            // criterion: the per-store switch ON plus a usable access token.
            DeliveryEnabled = storeSettings?.DeliveryEnabled ?? true,
            MercadoPagoEnabled = storeSettings is null
                || (storeSettings.MercadoPagoEnabled == true && storeSettings.MercadoPagoConfigured)
        };
    }
}
