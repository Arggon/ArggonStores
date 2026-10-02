namespace ArggonStores.Shared.Cart;

/// <summary>
/// Cart bounds shared by the API's upsert validation and the Blazor client's
/// defensive hydration clamps, so both sides enforce the exact same numbers
/// and cannot drift.
/// </summary>
public static class CartLimits
{
    /// <summary>
    /// Upper bound on the Quantity of a single cart line (issue #46): one cap for
    /// both unit and weight products. The server rejects upserts beyond it
    /// (<see cref="CartErrorCodes.QuantityTooLarge"/>), and the storefront cart's
    /// hydration clamps persisted lines to it (bug-crafted-cart-hydration-cap) —
    /// a crafted localStorage quantity must never render beyond what the server
    /// would accept on quantity grounds.
    /// </summary>
    public const decimal MaxQuantityPerLine = 10_000m;
}
