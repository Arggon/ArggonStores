namespace ArggonStores.Web.Services;

/// <summary>
/// In-memory snapshot of the most recently removed storefront cart line (OpenSpec
/// add-storefront-cart-line-remove-undo, design D2): captures exactly what is needed
/// to restore the line — identity, display name, quantity and unit — plus the price
/// and tax captured at removal time as a fallback when the product no longer resolves
/// on restore. Removal stays immediate (no soft-delete); only the last removal is
/// undoable (design Non-Goals: no multi-level stack).
/// </summary>
public sealed record StorefrontRemovedLineSnapshot(
    Guid ProductId,
    string ProductName,
    decimal Quantity,
    string UnitType,
    decimal UnitPrice,
    decimal TaxRate);
