using ArggonStores.Shared;
using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;

namespace ArggonStores.Application.Abstractions;

public interface ICartService
{
    Task<EcommerceCartDto?> GetCartByIdAsync(Guid id, Guid storeId);
    Task<bool> DeleteCartAsync(Guid id, Guid storeId);
    Task<UpsertCartResult> UpsertCartAsync(CreateOrUpdateCartRequest request, Guid storeId);
}
