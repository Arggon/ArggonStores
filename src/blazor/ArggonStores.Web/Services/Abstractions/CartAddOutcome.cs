namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Typed result of a cart add attempt, so every caller can tell a committed add
/// from a refusal instead of inferring it from the cart contents
/// (bug-pos-quick-add-bypasses-stock-gate).
/// </summary>
/// <remarks>
/// The state container is the single owner of the available-stock gate
/// (spec <c>pos-stock-validation-081</c> for the POS cart, spec
/// <c>storefront-cart-quantity-115</c> for the storefront cart):
/// <c>AddItem</c> refuses rather than clamps when the product has no sellable
/// stock left for this cart, and reports <see cref="OutOfStock"/> so the UI can
/// render the existing no-stock notice. It never throws for this condition, so
/// no page-level error boundary sees it. The two carts differ deliberately in
/// what the gate refuses: the POS gate refuses only a fully-reserved product
/// (merges clamp to the cap), while the storefront gate refuses any quantity
/// that would exceed the available stock — the storefront never clamps
/// quantities client-side.
/// </remarks>
public enum CartAddOutcome
{
    /// <summary>The product was added or merged into an existing cart line.</summary>
    Added,

    /// <summary>
    /// The add was refused: the product's store stock minus what the cart already
    /// reserves for it leaves nothing sellable (a restored line already above the
    /// current stock included). The cart is unchanged and no persistence ran.
    /// </summary>
    OutOfStock,
}
