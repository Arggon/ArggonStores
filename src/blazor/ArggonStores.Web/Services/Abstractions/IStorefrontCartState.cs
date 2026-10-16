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
    /// <summary>
    /// Snapshot of the most recently removed line (OpenSpec
    /// add-storefront-cart-line-remove-undo, design D2/D4): non-null while an undo
    /// offer is active. A newer removal replaces it; any other cart mutation, the
    /// restore itself, or an explicit dismissal clears it. In-memory only — it never
    /// survives a page reload.
    /// </summary>
    StorefrontRemovedLineSnapshot? PendingUndo { get; }
    event Action? OnChange;
    /// <summary>
    /// Fires when the pending-undo snapshot appears, is replaced, or is cleared
    /// (OpenSpec add-storefront-cart-line-remove-undo, task 1.1): lets the cart aside
    /// react to undo-offer lifecycle changes independently of general cart changes.
    /// Fires alongside <see cref="OnChange"/> for the same mutations.
    /// </summary>
    event Action? OnPendingUndoChanged;
    void SetSubdomain(string subdomain);
    Task InitializeAsync();
    /// <summary>
    /// Adds the product with the default grid step for its unit type (1 unit,
    /// 0.01 kg for weight) as a single mutation. The cart state is the single
    /// owner of the available-stock gate (spec <c>storefront-cart-quantity-115</c>,
    /// bug <c>storefront-cart-additem-has-no-stock-gate</c>): an add that would
    /// exceed the available stock — store stock minus what the cart already
    /// reserves for the product — is refused as
    /// <see cref="CartAddOutcome.OutOfStock"/> with the cart left untouched
    /// (no line, no merge, no persistence, no server sync), never an exception.
    /// Callers render the outcome instead of inferring it from the cart.
    /// </summary>
    Task<CartAddOutcome> AddItem(StorefrontProductDto product);
    /// <summary>
    /// Adds the product with an explicit quantity in a single mutation: creates or
    /// merges the line with the given quantity, using the confirmed quantity itself
    /// as the merge delta for the server-sync flow. See <see cref="AddItem(StorefrontProductDto)"/>
    /// for the default-step variant and the owned stock gate: a quantity above the
    /// remaining available stock is refused as
    /// <see cref="CartAddOutcome.OutOfStock"/> (adding exactly the remaining stock
    /// is allowed), with the cart untouched and no exception. The storefront never
    /// clamps quantities client-side; the server upsert and sale validation stay
    /// authoritative.
    /// </summary>
    Task<CartAddOutcome> AddItem(StorefrontProductDto product, decimal quantity);
    /// <summary>
    /// Converges the stock snapshot recorded on this cart's existing line for the
    /// product with stock the caller has just fetched (spec
    /// <c>storefront-cart-quantity-115</c>). This is the seam for the storefront
    /// paths that refuse <b>before</b> reaching
    /// <see cref="AddItem(StorefrontProductDto)"/> — the weight-entry modal opening
    /// with nothing addable left (its Confirm is disabled for every possible draft)
    /// and the product-detail page loading blocked by stock (the Agotado branch, or
    /// Agregar disabled because the cart reserves everything) — so a line whose
    /// recorded snapshot went stale cannot keep advertising an editing cap the
    /// server rejects (or hiding stock it now has). No-op when the cart holds no
    /// line for the product or the recorded snapshot already matches; otherwise the
    /// correction persists and notifies, while the line keeps its displayed
    /// quantity, editability and removability. Add paths that funnel into
    /// <see cref="AddItem(StorefrontProductDto)"/> (the catalog card's one-click
    /// unit add, a refused weight-modal confirmation) carry no separate correction:
    /// the add's own refusal refreshes the snapshot.
    /// </summary>
    Task RefreshStockSnapshot(StorefrontProductDto product);
    Task RemoveItem(Guid productId);
    /// <summary>
    /// Restores the most recently removed line from the pending-undo snapshot (OpenSpec
    /// add-storefront-cart-line-remove-undo, design D3): runs through the same mutation
    /// gate → persist → server-sync pipeline as any other mutation, so the existing
    /// 409/404 and insufficient-stock feedback paths apply unchanged. Merges into the
    /// line when the product is already back in the cart. Clears the snapshot on
    /// success; a no-op when no undo offer is pending.
    /// </summary>
    Task UndoRemoveAsync();
    /// <summary>
    /// Clears the pending-undo snapshot without restoring the line (the undo bar's
    /// explicit dismiss control). No-op when no offer is pending. Whatever offer is
    /// currently pending is cleared — callers that arm work against a specific
    /// captured offer (e.g. the expiry timer) must use
    /// <see cref="DismissPendingUndo(StorefrontRemovedLineSnapshot)"/> instead.
    /// </summary>
    void DismissPendingUndo();
    /// <summary>
    /// Identity-gated dismissal (task-issue-28): clears the pending-undo snapshot
    /// ONLY when the current offer is still the <paramref name="expected"/> instance
    /// the caller captured (e.g. when arming the expiry timer). A newer offer that
    /// replaced it survives — a stale timer expiry can no longer discard a
    /// freshly-created offer. No-op on any mismatch, including no offer pending.
    /// </summary>
    void DismissPendingUndo(StorefrontRemovedLineSnapshot expected);
    Task UpdateQuantity(Guid productId, decimal quantity);
    /// <summary>
    /// Recovery action for a line error (OpenSpec add-storefront-cart-line-remove-and-
    /// sync-errors): applies the server-known quantity when the error reported one —
    /// falling back to the locally-known available stock — and clears the line error.
    /// No-op when the line has no error or no quantity is known.
    /// </summary>
    Task ApplyServerQuantity(Guid productId);
    Task ClearCart();
    /// <summary>
    /// Clears the local cart after the server cart was already consumed by order
    /// creation (bug-issue-58): wipes items, the server-cart identity, and any
    /// pending delete/retry state WITHOUT issuing a server DELETE — order creation
    /// removed the server cart itself, so a DELETE here could only ever 404.
    /// </summary>
    Task ClearCartAfterOrder();
    decimal GetSubTotal();
    /// <summary>
    /// Whether taxes are enabled (task-flag-disable-taxes): with
    /// <c>Features:Taxes:Enabled</c> off, <see cref="GetTaxTotal"/> returns 0 and the
    /// storefront IVA UI (summary rows, per-rate breakdown, invalid-rate warning)
    /// hides.
    /// </summary>
    bool AreTaxesEnabled { get; }
    decimal GetTaxTotal();
    /// <summary>
    /// Effective line display amount (task-flag-disable-taxes): UnitPrice × Quantity
    /// plus tax only when taxes are enabled, so StorefrontCartLines' per-line price
    /// can never disagree with the gated <see cref="GetTaxTotal"/>.
    /// </summary>
    decimal GetEffectiveLineAmount(CartItem item);
    decimal GetTotal();
    /// <summary>
    /// Synchronizes the cart with the server, coalesced (task-coalesce-storefront-
    /// cart-sync-upserts-on-add): the call is still the barrier that awaits any
    /// previously-queued synchronization under the mutation gate, but a real upsert
    /// (or empty-cart delete) only leaves the client when the local cart holds
    /// unsynced changes — a content mutation, a guest↔customer token transition, or
    /// hydrated lines the server has not seen. A bare sync of an already-aligned cart
    /// is a no-op: the last successful upsert (or confirmed delete) already put the
    /// server cart where the local cart is, so re-sending the unchanged payload would
    /// only burn a round trip and race the checkout order POST. A FAILED sync leaves
    /// the cart unsynced, so a later bare sync (checkout submit, the aside's retry)
    /// retries the real request — a rejection can never be absorbed by the coalescing.
    /// </summary>
    Task SyncCartWithServer();
    /// <summary>
    /// Supplies the customer access token used by the server-cart sync so the API can
    /// stamp the upserted cart with the customer id (openspec
    /// add-customer-checkout-profile, design D3). Null/empty restores guest sync.
    /// </summary>
    void SetCustomerToken(string? accessToken);
}
