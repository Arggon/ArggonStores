namespace ArggonStores.Shared.Cart;

/// <summary>
/// Single source of truth for "reserved amount of a product already in the cart"
/// arithmetic (issue #49). Previously duplicated across the POS add-item flow
/// (now unified as PosAddItemModal), Storefront.razor.cs and
/// CheckoutFacade with subtly different per-line semantics; each variant is
/// preserved as its own entry point below so extraction is behavior-identical.
///
/// All sums are defensively clamped against crafted cart data (bug-issue-48): cart
/// state is hydrated from localStorage without sanitization, so negative per-line
/// amounts floor the sum at 0 and pathological magnitudes saturate instead of
/// throwing OverflowException. This is UI-convenience gating only — the server
/// remains authoritative for stock validation.
/// </summary>
public static class CartQuantityMath
{
    /// <summary>
    /// Sum of in-cart reserved amount for one product restricted to the given unit
    /// type, counting each line as <c>Weight ?? Quantity</c>. Matches the
    /// PosAddItemModal unit-mode in-cart quantity semantics (weight lines excluded
    /// by the unit-type filter; unit lines carry no Weight so Quantity is used).
    /// </summary>
    public static decimal ReservedQuantityFor(IEnumerable<CartItem> items, Guid productId, string unitType)
        => SumFor(items, productId, unitType, i => i.Weight ?? i.Quantity);

    /// <summary>
    /// Sum of in-cart reserved weight for one product restricted to weight lines,
    /// counting each line as <c>Weight ?? 0</c>. Matches the PosAddItemModal
    /// weight-mode in-cart weight semantics (lines with a null Weight contribute
    /// nothing).
    /// </summary>
    public static decimal ReservedWeightFor(IEnumerable<CartItem> items, Guid productId, string unitType)
        => SumFor(items, productId, unitType, i => i.Weight ?? 0m);

    /// <summary>
    /// Sum of in-cart <c>Quantity</c> for one product restricted to the given unit
    /// type. Matches the Storefront weight-max semantics, where storefront cart
    /// lines carry the weight in Quantity (no Weight column).
    /// </summary>
    public static decimal SumQuantityFor(IEnumerable<CartItem> items, Guid productId, string unitType)
        => SumFor(items, productId, unitType, i => i.Quantity);

    /// <summary>
    /// Per-line sale quantity for checkout payloads: weight lines use
    /// <c>Weight ?? 1</c>, unit lines use <c>Quantity</c>. Matches the CheckoutFacade
    /// sale-line mapping (MapSaleItems / MapPreviewItem).
    /// </summary>
    public static decimal SaleQuantity(CartItem item)
        => Math.Max(0, item.UnitType == CartItem.UnitTypeWeight ? (item.Weight ?? 1m) : item.Quantity);

    /// <summary>
    /// Shared filter + sum core (bug-issue-48). The clamp itself (bidirectional
    /// saturation at <see cref="decimal.MaxValue"/>/<see cref="decimal.MinValue"/>
    /// plus the floor at 0 so negative per-line amounts can never produce a
    /// negative reserved amount) lives in <see cref="SaturatingMath.Sum"/> — the
    /// single clamp point it shares with the cart money totals.
    /// </summary>
    private static decimal SumFor(
        IEnumerable<CartItem> items, Guid productId, string unitType, Func<CartItem, decimal> amount)
        => SaturatingMath.Sum(items
            .Where(i => i.ProductId == productId && i.UnitType == unitType)
            .Select(amount));
}
