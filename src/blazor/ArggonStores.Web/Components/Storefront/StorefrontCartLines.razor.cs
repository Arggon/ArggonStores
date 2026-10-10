using Microsoft.AspNetCore.Components;
using ArggonStores.Web.Services;

namespace ArggonStores.Web.Components.Storefront;

/// <summary>
/// Storefront cart lines list (issue #43 extraction): the per-line rendering of
/// the cart aside — emoji + name, quantity stepper (issue #263), per-line
/// total, remove control, and the per-line sync-error banners with their
/// "Ajustar" / "Eliminar artículo" actions (task 3.1). Purely presentational:
/// the parent aside owns the cart-state subscription and hands the current
/// lines/errors down as explicit parameters (design D1, no CascadingValue);
/// child → parent is <see cref="EventCallback"/> only.
/// </summary>
public partial class StorefrontCartLines : ComponentBase
{
    /// <summary>Cart lines in display order.</summary>
    [Parameter]
    public IReadOnlyList<Shared.Cart.CartItem> Lines { get; set; } = [];

    /// <summary>Per-line sync errors keyed by product id; a present entry renders the line's error banner.</summary>
    [Parameter]
    public IReadOnlyDictionary<Guid, CartLineError> LineErrors { get; set; } = new Dictionary<Guid, CartLineError>();

    /// <summary>Store-configured currency symbol; FormatMoney falls back to "$".</summary>
    [Parameter]
    public string? CurrencySymbol { get; set; }

    /// <summary>
    /// Resolves a cart line's category name for its emoji. The catalog lives on
    /// the page, so the parent forwards the lookup; null falls back to
    /// name-only matching in ProductEmoji.
    /// </summary>
    [Parameter]
    public Func<Shared.Cart.CartItem, string?>? CategoryLookup { get; set; }

    /// <summary>
    /// Whether taxes are enabled (task-flag-disable-taxes): with
    /// <c>Features:Taxes:Enabled</c> off the server charges no IVA, so the per-line
    /// price drops its tax term (mirroring StorefrontCartState.GetEffectiveLineAmount).
    /// Defaults to true so direct renders keep the historical tax-inclusive price.
    /// </summary>
    [Parameter]
    public bool TaxesEnabled { get; set; } = true;

    /// <summary>
    /// Raised when a line's QuantityStepper changes; the parent applies it to
    /// the cart state, which removes the line when the quantity reaches zero.
    /// </summary>
    [Parameter]
    public EventCallback<(Guid ProductId, decimal Quantity)> OnQuantityChanged { get; set; }

    /// <summary>Raised when the shopper removes a line (main control or the error banner's "Eliminar artículo").</summary>
    [Parameter]
    public EventCallback<Shared.Cart.CartItem> OnRemoveLine { get; set; }

    /// <summary>Raised when a line error's "Ajustar a cantidad disponible" is clicked.</summary>
    [Parameter]
    public EventCallback<Guid> OnAdjustLineError { get; set; }

    // Cap = max(the line's quantity, its captured stock snapshot) — the POS GetStockCap
    // max() policy (spec pos-stock-validation-081, mirrored here per task-storefront-
    // getcartlinemax-divergence): a normal line caps at its stock snapshot, and a line
    // already at or above its snapshot — a hydrated/restored line for an out-of-stock
    // (Stock <= 0) or over-sold product, including server-restored lines that carry no
    // stock yet — caps at its CURRENT quantity. Such a line stays editable (downward)
    // and removable but cannot grow; the previous Stock <= 0 → unbounded cap let it grow
    // without bound on the client. Overselling stays gated server-side
    // (see StorefrontCartState.UpdateQuantity): a live edit never clamps the line's
    // displayed quantity down, and the server's cart-upsert validation remains
    // authoritative for anything the snapshot cannot see.
    private static decimal GetCartLineMax(Shared.Cart.CartItem item) => Math.Max(item.Quantity, item.Stock);

    // The adjust action only makes sense when a quantity is known: either the server
    // reported one, or the insufficient-stock fallback resolved to the line's locally
    // captured stock (non-zero). Without a known quantity the action would no-op.
    private static bool CanAdjustLineError(CartLineError error)
        => error.ServerQuantity is not null;

    private string? GetCartLineCategory(Shared.Cart.CartItem item) => CategoryLookup?.Invoke(item);

    // Per-line display price: tax-inclusive when taxes are enabled, bare
    // UnitPrice * Quantity when the tax kill-switch is off — the same gate
    // StorefrontCartState applies to GetTaxTotal/GetEffectiveLineAmount, so line
    // prices and the IVA summary can never disagree (task-flag-disable-taxes).
    private decimal GetLineDisplayAmount(Shared.Cart.CartItem item) =>
        TaxesEnabled
            ? item.UnitPrice * item.Quantity * (1 + item.TaxRate)
            : item.UnitPrice * item.Quantity;
}
