using ArggonStores.Shared.Account;

namespace ArggonStores.Web.Services.Abstractions;







public interface IAddressService
{

    Task<IReadOnlyList<CustomerAddressDto>> GetAddressesAsync(CancellationToken ct = default);


    Task<CustomerAddressDto> CreateAsync(CustomerAddressRequest request, CancellationToken ct = default);


    Task SetDefaultAsync(Guid addressId, CancellationToken ct = default);


    Task<CustomerAddressDto> UpdateAsync(Guid addressId, CustomerAddressRequest request, CancellationToken ct = default);


    Task DeleteAsync(Guid addressId, CancellationToken ct = default);
}
