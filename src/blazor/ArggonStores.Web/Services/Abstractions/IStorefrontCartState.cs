using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services.Abstractions;

public interface IStorefrontCartState
{
    IReadOnlyList<CartItem> Items { get; }
    Guid? CurrentCartId { get; }
    /// <summary>
    /// Server sync failures attributed per cart line (OpenSpec
    /// add-storefront-cart-line-remove-and-sync-errors): keyed by product id. Entries
    /// clear on a successful sync, a quantity change, or removal of the line.
    /// </summary>
    IReadOnlyDictionary<Guid, CartLineError> LineErrors { get; }
    /// <summary>
    /// Cart-level sync failure that no single line is attributable to (OpenSpec
    /// add-storefront-cart-line-remove-and-sync-errors, "Generic sync failure"): set
    /// when a sync fails without a pending Add/Update product (bare sync, remove/clear,
    /// empty-cart delete). Clears on a successful sync, subdomain re-initialization,
    /// or a successful retry.
    /// </summary>
    CartLineError? CartError { get; }
    /// <summary>
    /// True while a server-cart synchronization is in flight (OpenSpec
    /// add-storefront-cart-add-feedback-and-sync-status, D3): set around the whole
    /// sync cycle (including 404 retry and 409 conflict resolution) and cleared on
    /// completion — success, failure, or early return. Drives the storefront
    /// "Guardando…" indicator without replacing the error banners.
    /// </summary>
    bool IsSyncing { get; }
    event Action? OnChange;
    void SetSubdomain(string subdomain);
    Task InitializeAsync();
    Task AddItem(StorefrontProductDto product);
    /// <summary>
    /// Adds the product with an explicit quantity in a single mutation: creates or
    /// merges the line with the given quantity, using the confirmed quantity itself
    /// as the merge delta for the server-sync flow. See <see cref="AddItem(StorefrontProductDto)"/>
    /// for the default-step variant.
    /// </summary>
    Task AddItem(StorefrontProductDto product, decimal quantity);
    Task RemoveItem(Guid productId);
    Task UpdateQuantity(Guid productId, decimal quantity);
    /// <summary>
    /// Recovery action for a line error (OpenSpec add-storefront-cart-line-remove-and-
    /// sync-errors): applies the server-known quantity when the error reported one —
    /// falling back to the locally-known available stock — and clears the line error.
    /// No-op when the line has no error or no quantity is known.
    /// </summary>
    Task ApplyServerQuantity(Guid productId);
    Task ClearCart();
    void ClearServerCartId();
    decimal GetSubTotal();
    decimal GetTaxTotal();
    decimal GetTotal();
    Task SyncCartWithServer();
    /// <summary>
    /// Supplies the customer access token used by the server-cart sync so the API can
    /// stamp the upserted cart with the customer id (openspec
    /// add-customer-checkout-profile, design D3). Null/empty restores guest sync.
    /// </summary>
    void SetCustomerToken(string? accessToken);
}
