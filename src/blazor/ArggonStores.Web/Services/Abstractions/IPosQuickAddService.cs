namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for POS keyboard quick-add shortcuts: indexed top-selling product
/// adds plus delegation to <see cref="ICartState"/> selection commands.
/// </summary>
public interface IPosQuickAddService
{
    /// <summary>Adds the top-selling product at the given 1-based index (1-9) to the cart. No-op when out of range or unavailable.</summary>
    Task AddByIndexAsync(int index);
    /// <summary>Moves cart selection to the previous item.</summary>
    Task SelectPreviousAsync();
    /// <summary>Moves cart selection to the next item.</summary>
    Task SelectNextAsync();
    /// <summary>Removes the currently selected cart item.</summary>
    Task RemoveSelectedAsync();
}
