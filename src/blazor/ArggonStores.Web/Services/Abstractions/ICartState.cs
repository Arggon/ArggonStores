using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for shopping cart state management with localStorage persistence
/// and reactive notifications via <see cref="OnChange"/>.
/// Supports item selection, quantity updates, and tax calculation.
/// </summary>
public interface ICartState
{
    /// <summary>Gets the current list of items in the cart.</summary>
    IReadOnlyList<CartItem> Items { get; }
    /// <summary>Gets or sets the currently selected item index for keyboard-driven POS workflows.</summary>
    int SelectedIndex { get; set; }

    /// <summary>Fires when the cart state changes (items added/removed/updated, cart cleared).</summary>
    event Action? OnChange;

    /// <summary>Loads the persisted cart from localStorage on app startup.</summary>
    Task InitializeAsync();
    /// <summary>Adds a product to the cart with optional weight and quantity.</summary>
    Task AddItem(ProductDto product, decimal? weight = null, int quantity = 1);
    /// <summary>
    /// Whether the product still has sellable stock for the cart: the product's
    /// store stock minus what the cart already reserves for it, never negative.
    /// Unit products are gated to whole units (floored stock and reservation);
    /// weight products to a positive remaining weight. Direct-add paths (e.g.
    /// the scanner) use this to apply the same gate as the search/entry-modal
    /// flow — see <c>pos-stock-validation-081</c>.
    /// </summary>
    bool HasAvailableStock(ProductDto product);
    /// <summary>Moves selection to the next item in the cart.</summary>
    Task SelectNext();
    /// <summary>Moves selection to the previous item in the cart.</summary>
    Task SelectPrevious();
    /// <summary>Removes the currently selected item from the cart.</summary>
    Task RemoveSelected();
    /// <summary>Removes the item at the specified index from the cart.</summary>
    Task RemoveItem(int index);
    /// <summary>Updates the quantity of the item at the specified index.</summary>
    Task UpdateQuantity(int index, decimal qty);
    /// <summary>Clears all items from the cart and removes it from localStorage.</summary>
    Task ClearCart();
    /// <summary>Calculates the subtotal (sum of all item totals before tax).</summary>
    decimal GetSubTotal();
    /// <summary>Calculates the total tax amount for all items in the cart.</summary>
    decimal GetTaxTotal();
    /// <summary>Calculates the grand total (subtotal + tax).</summary>
    decimal GetTotal();
    /// <summary>
    /// Gets the maximum quantity or weight the item can reach given its stock snapshot:
    /// floored stock for unit items, or the greater of the current weight and stock for weight items.
    /// </summary>
    decimal GetStockCap(CartItem item);
}
