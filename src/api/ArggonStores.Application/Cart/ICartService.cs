using ArggonStores.Application.Cart;
using ArggonStores.Shared.Products;
using ErrorOr;

namespace ArggonStores.Application.Cart;

public interface ICartService
{
    Task<EcommerceCartDto?> GetCartByIdAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default);
    Task<bool> DeleteCartAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default);
    Task<ErrorOr<UpsertCartResult>> UpsertCartAsync(CreateOrUpdateCartRequest request, Guid storeId, CancellationToken cancellationToken = default);
}
