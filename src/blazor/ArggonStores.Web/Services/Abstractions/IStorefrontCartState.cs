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
    /// <summary>
    /// Supplies the customer access token used by the server-cart sync so the API can
    /// stamp the upserted cart with the customer id (openspec
    /// add-customer-checkout-profile, design D3). Null/empty restores guest sync.
    /// </summary>
    void SetCustomerToken(string? accessToken);
}
