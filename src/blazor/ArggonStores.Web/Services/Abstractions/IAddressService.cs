using ArggonStores.Shared.Account;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Customer saved-address book operations against <c>/api/account/addresses</c>
/// (openspec add-customer-checkout-profile, tasks 2.3 / design D2). Requires an
/// authenticated customer session; calls carry the bearer token, browser credentials
/// (for the session + antiforgery cookies) and the antiforgery header.
/// </summary>
public interface IAddressService
{
    /// <summary>Lists the session customer's saved addresses.</summary>
    Task<IReadOnlyList<CustomerAddressDto>> GetAddressesAsync(CancellationToken ct = default);

    /// <summary>Saves a new address on the customer's profile.</summary>
    Task<CustomerAddressDto> CreateAsync(CustomerAddressRequest request, CancellationToken ct = default);

    /// <summary>Marks the address as the customer's default.</summary>
    Task SetDefaultAsync(Guid addressId, CancellationToken ct = default);

    /// <summary>Updates an address owned by the session customer.</summary>
    Task<CustomerAddressDto> UpdateAsync(Guid addressId, CustomerAddressRequest request, CancellationToken ct = default);

    /// <summary>Deletes an address owned by the session customer.</summary>
    Task DeleteAsync(Guid addressId, CancellationToken ct = default);
}
