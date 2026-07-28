using ArggonStores.Application.Cart;
using ArggonStores.Shared.Products;

namespace ArggonStores.Application.Cart;

public interface ICartService
{
    Task<EcommerceCartDto?> GetCartByIdAsync(Guid id, Guid storeId);
    Task<bool> DeleteCartAsync(Guid id, Guid storeId);
    Task<UpsertCartResult> UpsertCartAsync(CreateOrUpdateCartRequest request, Guid storeId);
}
