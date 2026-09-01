using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services.Abstractions;

public interface IStorefrontCartState
{
    IReadOnlyList<CartItem> Items { get; }
    Guid? CurrentCartId { get; }
    event Action? OnChange;
    void SetSubdomain(string subdomain);
    Task InitializeAsync();
    Task AddItem(StorefrontProductDto product);
    Task RemoveItem(Guid productId);
    Task UpdateQuantity(Guid productId, decimal quantity);
    Task ClearCart();
    void ClearServerCartId();
    decimal GetSubTotal();
    decimal GetTaxTotal();
    decimal GetTotal();
    Task SyncCartWithServer();
}
