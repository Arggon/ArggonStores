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
    /// <summary>
    /// Adds a product to the cart with optional weight and quantity, reporting the
    /// typed outcome. This method is the <b>single owner of the available-stock
    /// gate</b> (spec <c>pos-stock-validation-081</c>): an add with no sellable
    /// stock left for this cart is refused with
    /// <see cref="CartAddOutcome.OutOfStock"/> and the cart is left unchanged, so no
    /// call site can add an out-of-stock product by skipping a local check. The
    /// refusal never throws — callers render it with their existing notice.
    /// </summary>
    Task<CartAddOutcome> AddItem(ProductDto product, decimal? weight = null, int quantity = 1);
    /// <summary>
    /// Whether the product still has sellable stock for the cart: the product's
    /// store stock minus what the cart already reserves for it, never negative.
    /// Unit products are gated to whole units (floored stock and reservation);
    /// weight products to a positive remaining weight. <see cref="AddItem"/> applies
    /// this gate itself; paths that must decide before reaching the cart (not
    /// opening a modal — e.g. the scanner or the POS quick-add hotkey) consult it
    /// directly so the refusal surfaces on their own surface.
    /// </summary>
    bool HasAvailableStock(ProductDto product);
    /// <summary>
    /// Converges the stock snapshot recorded on this cart's existing line for the
    /// product with stock the caller has just fetched (spec
    /// <c>pos-stock-validation-081</c>). This is the seam for the paths that refuse
    /// <b>before</b> reaching <see cref="AddItem"/> — the blocked search row, the
    /// scanner's up-front gate and the add-item modal's availability check — so a
    /// line whose recorded snapshot went stale cannot keep advertising a cap the
    /// server rejects (or hiding stock it now has). No-op when the cart holds no
    /// line for the product or the recorded snapshot already matches; otherwise the
    /// correction persists and notifies, while the line keeps its displayed
    /// quantity, editability and removability.
    /// </summary>
    Task RefreshStockSnapshot(ProductDto product);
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
    /// <summary>
    /// Whether taxes are enabled (task-flag-disable-taxes): with
    /// <c>Features:Taxes:Enabled</c> off, <see cref="GetTaxTotal"/> returns 0 and the
    /// POS tax UI (the checkout panel's "Impuesto" row) hides.
    /// </summary>
    bool AreTaxesEnabled { get; }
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
