namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for POS keyboard quick-add shortcuts: indexed top-selling product
/// adds plus delegation to <see cref="ICartState"/> selection commands.
/// </summary>
public interface IPosQuickAddService
{
    /// <summary>
    /// Raised when a quick-add is refused because the cart has no sellable stock
    /// left for the product (the gate owned by <see cref="ICartState.AddItem"/>,
    /// spec <c>pos-stock-validation-081</c>). The POS page renders it with the same
    /// visible no-stock notice the search and scanner paths show — the service shows
    /// no UI itself, matching the decoupled-layout communication of
    /// <see cref="IShiftActionService"/>.
    /// </summary>
    event Action? OutOfStockRefused;

    /// <summary>Adds the top-selling product at the given 1-based index (1-9) to the cart. No-op when out of range or unavailable.</summary>
    Task AddByIndexAsync(int index);
    /// <summary>Moves cart selection to the previous item.</summary>
    Task SelectPreviousAsync();
    /// <summary>Moves cart selection to the next item.</summary>
    Task SelectNextAsync();
    /// <summary>Removes the currently selected cart item.</summary>
    Task RemoveSelectedAsync();
}
