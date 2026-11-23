using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services.Abstractions;

public interface IStorefrontCartState
{
    IReadOnlyList<CartItem> Items { get; }
    Guid? CurrentCartId { get; }





    IReadOnlyDictionary<Guid, CartLineError> LineErrors { get; }







    CartLineError? CartError { get; }







    bool IsSyncing { get; }







    StorefrontRemovedLineSnapshot? PendingUndo { get; }
    event Action? OnChange;






    event Action? OnPendingUndoChanged;
    void SetSubdomain(string subdomain);
    Task InitializeAsync();











    Task<CartAddOutcome> AddItem(StorefrontProductDto product);











    Task<CartAddOutcome> AddItem(StorefrontProductDto product, decimal quantity);


















    Task RefreshStockSnapshot(StorefrontProductDto product);
    Task RemoveItem(Guid productId);








    Task UndoRemoveAsync();







    void DismissPendingUndo();







    void DismissPendingUndo(StorefrontRemovedLineSnapshot expected);
    Task UpdateQuantity(Guid productId, decimal quantity);






    Task ApplyServerQuantity(Guid productId);
    Task ClearCart();






    Task ClearCartAfterOrder();
    decimal GetSubTotal();






    bool AreTaxesEnabled { get; }
    decimal GetTaxTotal();





    decimal GetEffectiveLineAmount(CartItem item);
    decimal GetTotal();













    Task SyncCartWithServer();





    void SetCustomerToken(string? accessToken);
}
