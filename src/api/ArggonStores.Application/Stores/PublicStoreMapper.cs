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
    public static PublicStoreDto ToPublicStoreDto(StoreDto store, PosSettings posSettings)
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
            CurrencyCode = posSettings.CurrencyCode.Trim()
        };
    }
}
