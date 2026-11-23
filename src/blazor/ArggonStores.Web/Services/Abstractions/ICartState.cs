using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services.Abstractions;






public interface ICartState
{

    IReadOnlyList<CartItem> Items { get; }

    int SelectedIndex { get; set; }


    event Action? OnChange;


    Task InitializeAsync();









    Task<CartAddOutcome> AddItem(ProductDto product, decimal? weight = null, int quantity = 1);









    bool HasAvailableStock(ProductDto product);












    Task RefreshStockSnapshot(ProductDto product);

    Task SelectNext();

    Task SelectPrevious();

    Task RemoveSelected();

    Task RemoveItem(int index);

    Task UpdateQuantity(int index, decimal qty);

    Task ClearCart();

    decimal GetSubTotal();





    bool AreTaxesEnabled { get; }

    decimal GetTaxTotal();

    decimal GetTotal();




    decimal GetStockCap(CartItem item);
}
