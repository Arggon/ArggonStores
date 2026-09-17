namespace ArggonStores.Web.Services;

/// <summary>
/// A server-side cart synchronization failure attributed to a single cart line
/// (OpenSpec add-storefront-cart-line-remove-and-sync-errors, design D1). The UI
/// renders it as a non-blocking inline banner on the affected line with recovery
/// actions. <see cref="ServerQuantity"/> carries the server-known available quantity
/// when one is reported; the "adjust" recovery action is hidden when it is absent.
/// </summary>
/// <param name="Code">Machine-readable error code (e.g. "insufficient-stock").</param>
/// <param name="DisplayMessage">Buyer-facing message, ready for the inline banner.</param>
/// <param name="ServerQuantity">Server-reported available quantity, when known.</param>
public sealed record CartLineError(string Code, string DisplayMessage, decimal? ServerQuantity);
