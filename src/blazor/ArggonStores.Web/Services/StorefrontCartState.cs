using System.Text.Json;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

public class StorefrontCartState : CartStateBase<CartItem>, IStorefrontCartState
{
    private readonly IStorefrontService _storefrontService;
    private readonly ILogger<StorefrontCartState> _logger;
    private readonly IFeatureFlags _featureFlags;
    private readonly TimeProvider _timeProvider;
    private string _subdomain = string.Empty;
    private Guid? _currentCartId;
    private const string StorageKeyPrefix = "storefront_cart_";
    private const string CartSyncFailedMessage = "No pudimos guardar tu carrito. Inténtalo de nuevo.";
    private const string CartRateLimitedCode = "cart-rate-limited";

    // Idempotency marker (design D4, OpenSpec 227): subdomain whose storage this instance
    // has already loaded. Null until an initialization completes a storage read for a
    // concrete (non-empty) key; a swallowed read failure leaves it untouched so a later
    // call can retry. Compared against _subdomain, so SetSubdomain to a different
    // storefront invalidates prior initialization without any change to SetSubdomain.
    private string? _initializedForSubdomain;

    // Pending mutation intent (OpenSpec 241, task 1.1; collapsed into the nullable
    // PendingMutation record struct per task-issue-44): what the in-flight mutation means,
    // so the 409 conflict resolution can tell additive (Add) from absolute (Update/Remove/
    // Clear) intent without threading a parameter through the re-enterable sync core.
    // Set inside the same mutation-gate scope that performs the mutation and cleared after
    // SyncCartWithServerCoreAsync completes (including its conflict resolution, which runs
    // inside the core) — via try/finally, so a failed sync can never leave stale intent.
    // Null IS the "no intent" state (the former CartMutationKind.None).
    private enum CartMutationKind { Add, Update, Remove, Clear }

    // ProductId: the product the pending mutation touches — the Add delta's target or the
    // updated line a failed non-409 sync attributes the error to (OpenSpec add-storefront-
    // cart-line-remove-and-sync-errors, task 1.1; the former parallel _pendingAddProductId/
    // _pendingUpdateProductId — only one mutation is ever in flight, and Remove/Clear carry
    // no product). AddDelta: the quantity THIS AddItem call added (it may merge into an
    // existing line by incrementing), so a conflict merge can re-apply the delta, not the
    // whole line. Decimal because CartItem.Quantity (Shared/Cart/CartItem.cs) is decimal
    // and weight-based products step in 0.1 increments (OpenSpec fix-storefront-cart-
    // weight-quantities, D1/D2).
    private readonly record struct PendingMutation(
        CartMutationKind Kind,
        Guid? ProductId,
        decimal AddDelta);

    private PendingMutation? _pendingMutation;

    // Pending server-cart delete (OpenSpec 241/F4, task 1.1): set when the empty-cart
    // delete fails so the retained _currentCartId stays a deliberate retry handle, not
    // a forgotten one. Cleared only on a confirmed delete outcome (success or 404) and
    // by a successful upsert reviving the cart — it is a log/retry-intent marker only.
    // Deliberately kept OUTSIDE PendingMutation: unlike the mutation intent, it survives
    // across syncs until a confirmed delete outcome.
    private bool _deletePending;

    // Per-line sync errors surfaced to the UI (design D1). Only mutated while holding the
    // mutation gate. Entries clear on a successful sync, a quantity change, or removal.
    private readonly Dictionary<Guid, CartLineError> _lineErrors = new();

    public IReadOnlyDictionary<Guid, CartLineError> LineErrors => _lineErrors;

    // CartPolicy 429 backoff (issue #45): when a sync fails with 429 + Retry-After, the
    // window until which ALL sync attempts (upsert, empty-cart delete retry, 404
    // re-create) are suppressed — one rejected request must not turn into N against the
    // fixed window. Set only while holding the mutation gate; a 429 WITHOUT a usable
    // Retry-After never arms it (those stay on the existing generic failure paths).
    // Exposed to tests (InternalsVisibleTo ArggonStores.Web.Tests) so FakeTimeProvider
    // can assert the suppression boundary directly.
    private DateTimeOffset? _rateLimitedUntil;

    internal DateTimeOffset? RateLimitedUntil => _rateLimitedUntil;

    // Pending-undo snapshot (OpenSpec add-storefront-cart-line-remove-undo, design D2/D4):
    // the most recently removed line, captured in RemoveItemCoreAsync so BOTH removal
    // paths (delete button, quantity → 0) produce an undo offer. A newer removal replaces
    // it; any other cart mutation, the restore itself, or an explicit dismissal clears it.
    // Set/cleared only while holding the mutation gate. In-memory only — never persisted.
    private StorefrontRemovedLineSnapshot? _pendingUndo;

    public StorefrontRemovedLineSnapshot? PendingUndo => _pendingUndo;

    /// <inheritdoc cref="IStorefrontCartState.OnPendingUndoChanged" />
    public event Action? OnPendingUndoChanged;

    // Raises the undo-offer lifecycle notification with the same error isolation the
    // base OnChange provides (a failing subscriber must not crash the state container).
    private void NotifyPendingUndoChanged()
    {
        try
        {
            OnPendingUndoChanged?.Invoke();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Storefront cart OnPendingUndoChanged subscriber threw");
        }
    }

    // Cart-level sync error (OpenSpec add-storefront-cart-line-remove-and-sync-errors,
    // "Generic sync failure"): set only when a swallowed sync failure has no applicable
    // pending product line. Same mutation/lifecycle discipline as _lineErrors.
    private CartLineError? _cartError;

    public CartLineError? CartError => _cartError;

    // Sync-in-progress flag (OpenSpec add-storefront-cart-add-feedback-and-sync-status,
    // design D3): true only while SyncCartWithServerCoreAsync's whole cycle runs — the
    // upsert, the 404 re-create retry, and the 409 conflict resolution all live inside
    // it. Toggled through SetSyncing, which notifies only on real transitions so the UI
    // indicator appears/disappears without redundant OnChange storms.
    private bool _isSyncing;

    public bool IsSyncing => _isSyncing;

    // Unsynced-changes flag (task-coalesce-storefront-cart-sync-upserts-on-add): true
    // while the local cart may NOT be mirrored on the server, so a synchronization is
    // actually owed. Set by every content mutation, by a customer-token has/has-not
    // transition (the server's customer stamp context changed; a same-session token
    // RENEWAL is not a stamping change), and by hydration of stored lines (the server
    // cart identity is not persisted, so hydrated lines were never seen by this
    // server cart). Cleared ONLY by outcomes that genuinely align the two sides: a
    // successful upsert (which carried the current token context), a confirmed
    // empty-cart delete, the empty-cart-with-no-identity no-op, the second-conflict
    // server adoption, the post-order local clear, and a (re)initialization that
    // settled on the hydrated state. A FAILED sync deliberately leaves it set, so the
    // next bare sync (checkout submit, the aside's retry) retries the REAL upsert and
    // a rejection can never be silently absorbed by the coalescing. Mutations set it
    // before entering the sync core, so mutation-driven syncs always run; only BARE
    // syncs of an already-aligned cart are skipped (no redundant re-upsert of an
    // unchanged payload — the redundant round trips the CI trace observed between the
    // add, the post-login resync and the checkout submit).
    // Exposed to tests (InternalsVisibleTo ArggonStores.Web.Tests) so the skip
    // decision can be asserted directly.
    private bool _syncPending;

    internal bool SyncPendingForTests => _syncPending;

    private void SetSyncing(bool value)
    {
        if (_isSyncing == value)
            return;

        _isSyncing = value;
        NotifyStateChanged();
    }

    /// <summary>Server-side cart identifier, if one has been synced.</summary>
    public Guid? CurrentCartId => _currentCartId;

    public StorefrontCartState(LocalStorage storage, IStorefrontService storefrontService, ILogger<StorefrontCartState> logger, IFeatureFlags featureFlags, TimeProvider? timeProvider = null)
        : base(storage, logger, timeProvider)
    {
        _storefrontService = storefrontService;
        _logger = logger;
        _featureFlags = featureFlags;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public void SetSubdomain(string subdomain) => _subdomain = subdomain;

    // Customer bearer token for the server-cart sync (openspec
    // add-customer-checkout-profile, design D3): when present, the upsert carries the
    // Authorization header so the API stamps EcommerceCart with the customer id. The
    // localStorage items themselves survive login untouched — this only rebinds identity
    // of the server-side cart on the next sync.
    private string? _customerAccessToken;

    // Coalescing flag (task-coalesce-storefront-cart-sync-upserts-on-add): a transition
    // between "carries a token" and "guest" changes the server's customer-stamp context,
    // so the next bare sync owes one real upsert. A token RENEWAL within the same state
    // (token -> different token) is deliberately NOT a transition: the renewed bearer
    // stamps the very same customer id, so re-upserting an unchanged payload would only
    // recreate the submit-time race the coalescing removes — and this call runs on every
    // session OnChange (including the silent refresh inside checkout submit, which fires
    // the catalog's fire-and-forget post-login sync).
    public void SetCustomerToken(string? accessToken)
    {
        var hadToken = !string.IsNullOrEmpty(_customerAccessToken);
        var hasToken = !string.IsNullOrEmpty(accessToken);
        _customerAccessToken = accessToken;
        if (hadToken != hasToken)
            _syncPending = true;
    }

    private string StorageKey => $"{StorageKeyPrefix}{_subdomain}";

    // Idempotent per storage key (design D4, OpenSpec 227): the storefront page
    // (Storefront.razor.cs) runs SetSubdomain + InitializeAsync, and a re-invocation for
    // the active key is a no-op instead of re-appending the stored lines (spec: "Two
    // components initialize the same cart instance"). A subdomain change invalidates the
    // marker and forces a fresh load, which replaces in-memory contents so lines of the
    // previous storefront never survive (kept inside the shared mutation gate).
    public override async Task InitializeAsync()
    {
        // Flush-before-read (design D3): a pending debounced write must land before we
        // read storage back, or the load could observe a stale snapshot. Swallow wrapper:
        // a storage failure must not break app initialization (issue #260 rethrows only
        // on the public awaited flush).
        await FlushPendingPersistAndSwallowAsync();

        await RunGatedAsync(async () =>
        {
            if (_initializedForSubdomain == _subdomain)
                return;

            var replacedItems = MutableItems.Count > 0;
            MutableItems.Clear();
            // Tenant isolation is enforced locally (not by a server-side 404): when this
            // is a re-initialization for a DIFFERENT storefront, drop the previous cart
            // identity and any pending delete so a retry armed for store A can never fire
            // against store B. A first initialization (null marker) has nothing to drop —
            // and must not clobber an identity a mutation raced ahead of init to set.
            if (!string.IsNullOrEmpty(_initializedForSubdomain) && _initializedForSubdomain != _subdomain)
            {
                _currentCartId = null;
                _deletePending = false;
                // Line errors belong to the previous tenant's cart: keep them from
                // rendering as phantom banners against store B's lines.
                _lineErrors.Clear();
                _cartError = null;
            }

            var notified = false;
            try
            {
                var stored = await Storage.GetItemAsStringAsync(StorageKey);
                if (!string.IsNullOrEmpty(stored))
                {
                    var data = JsonSerializer.Deserialize<StorefrontCartData>(stored);
                    if (data != null)
                    {
                        foreach (var item in data.Items)
                        {
                            if (!Guid.TryParse(item.ProductId, out var productGuid))
                                continue;

                            // localStorage is untrusted input (F4, defense in depth): drop
                            // corrupted lines (non-positive quantity / negative price)
                            // instead of loading them into the cart.
                            if (item.Quantity <= 0 || (item.UnitPrice ?? 0) < 0)
                                continue;

                            // Crafted-magnitude clamp (bug-crafted-cart-hydration-cap): the
                            // drop filter above bounds sign, not magnitude, so a hand-edited
                            // quantity (the $3.78B-render class) hydrated verbatim and only
                            // met the server at the NEXT mutation's upsert. Bound the hydrated
                            // quantity to the server's own accepted per-line cap
                            // (CartLimits.MaxQuantityPerLine — the exact constant the upsert
                            // validates, shared so the two cannot drift): no restored line can
                            // render beyond what the server would accept on quantity grounds,
                            // and a legit cart never changes (no server-accepted line exceeds
                            // the cap). Restore-time defense only: quantities within the cap
                            // pass untouched — no grid snapping here (the off-grid rule stays
                            // owned by the sync-boundary snap, spec storefront-cart-quantity-
                            // 115), and the live no-clamp contract of AddItem/UpdateQuantity
                            // is untouched. The LIVE stock ceiling is deliberately NOT
                            // applied: hydration runs before the first products fetch and the
                            // persisted Stock snapshot is itself untrusted localStorage, so
                            // this clamp is structural; the add gate, the refusal snapshot
                            // refresh and the server's upsert validation stay authoritative
                            // for stock.
                            var clampedQuantity = Math.Min(item.Quantity, CartLimits.MaxQuantityPerLine);

                            MutableItems.Add(new CartItem
                            {
                                ProductId = productGuid,
                                ProductName = item.ProductName ?? string.Empty,
                                Barcode = item.Barcode,
                                UnitType = item.UnitType ?? CartItem.UnitTypeUnit,
                                UnitPrice = item.UnitPrice ?? 0,
                                TaxRate = item.TaxRate ?? 0,
                                Quantity = clampedQuantity,
                                // Same untrusted-input rule: bound the persisted stock snapshot
                                // into int range so the editing cap rendered from it
                                // (StorefrontCartLines' GetCartLineMax) cannot advertise a
                                // crafted magnitude — the clamp POS applies at read time in
                                // GetStockCap, applied at the storefront's only defensive seam
                                // (hydration).
                                Stock = Math.Clamp(item.Stock ?? 0, 0m, int.MaxValue)
                            });
                        }
                        NotifyStateChanged();
                        notified = true;
                    }
                }

                // Only a run with a concrete storage key and a completed read marks the
                // key as initialized; an empty subdomain has no real key, so a later
                // call (after SetSubdomain) must re-initialize.
                if (!string.IsNullOrEmpty(_subdomain))
                {
                    _initializedForSubdomain = _subdomain;
                    // Coalescing flag (task-coalesce-storefront-cart-sync-upserts-on-add):
                    // the server cart identity is NOT persisted, so hydrated lines were
                    // never seen by any server cart this session knows about — the next
                    // sync genuinely owes an upsert (it re-creates the server cart). An
                    // empty hydration leaves the sides aligned (nothing local, nothing
                    // server-known), so a bare sync can skip.
                    _syncPending = MutableItems.Count > 0;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to load persisted cart for storefront {Subdomain}", _subdomain);
            }

            // A re-initialization that dropped in-memory lines (previous storefront had
            // items, the new key stores nothing) still notifies subscribers.
            if (replacedItems && !notified)
                NotifyStateChanged();
        });
    }

    public Task<CartAddOutcome> AddItem(StorefrontProductDto product)
        => AddItem(product, CartItem.QuantityGridFor(product.UnitType));

    public async Task<CartAddOutcome> AddItem(StorefrontProductDto product, decimal quantity)
    {
        // Single owner of the available-stock gate (spec storefront-cart-quantity-115,
        // bug-storefront-cart-additem-has-no-stock-gate): every storefront add path
        // funnels here, so no call site can put a line past the stock by relying on
        // its own local check — the catalog card, the weight-modal confirm and the
        // product-detail page keep their affordance pre-gates (disabled buttons,
        // stepper maxima, CanAdd) and this container gate backstops them, the same
        // arrangement the POS learned in #519 (one owner; call-site gates are
        // conveniences, never the rule).
        //
        // Refuse (never clamp, never throw) so the caller can render the one
        // "Producto sin stock" notice and no page error boundary ever sees the
        // condition. The storefront contract stays deliberately no-clamp (see
        // UpdateQuantity): a quantity that would exceed the available stock is
        // refused whole, and adding exactly the remaining stock is allowed — the
        // same CartQuantityMath sum the weight modal's GetWeightMax and the
        // product-detail MaxQuantity render from, so the gate can never disagree
        // with the UI's own ceiling. The server's upsert validation and SaleService
        // fulfillment stay authoritative for what this client-side snapshot cannot
        // see (concurrent sales, other tabs, other carts).
        var outcome = CartAddOutcome.Added;

        await RunGatedAsync(async () =>
        {
            if (!product.InStock || quantity <= 0 || quantity > SellableStockFor(product))
            {
                outcome = CartAddOutcome.OutOfStock;
                // The refusal is the one moment fresh stock data exists inside the
                // cart state: refresh the existing line's recorded stock snapshot —
                // quantity, membership and line total stay untouched (the line
                // remains editable and removable) — so its editing cap and the +/-
                // stepper stop advertising stock the server rejects. A refused add
                // is otherwise a pinned no-op: no persist, no sync, no undo-clear,
                // no notification beyond that correction.
                RefreshStockSnapshotOnRefusal(product);
                return;
            }

            var existingIndex = MutableItems.FindIndex(i => i.ProductId == product.Id);
            // The delta for the Add intent is the quantity this call adds (never the
            // whole line), so a conflict merge can re-apply only what this call added —
            // see MergeServerCartWithLocalItems.

            if (existingIndex >= 0)
            {
                var existing = MutableItems[existingIndex];
                // Saturating add: a crafted near-MaxValue stored Quantity must not
                // throw on merge (bug-issue-48 class).
                existing.Quantity = SaturatingMath.Add(existing.Quantity, quantity);
            }
            else
            {
                MutableItems.Add(new CartItem
                {
                    ProductId = product.Id,
                    ProductName = product.Name,
                    Barcode = product.Barcode,
                    UnitType = product.UnitType,
                    UnitPrice = product.Price,
                    TaxRate = product.TaxRate,
                    Quantity = quantity,
                    Stock = product.AvailableStock
                });
            }

            SchedulePersist();
            _pendingMutation = new PendingMutation(CartMutationKind.Add, product.Id, quantity);
            // The cart contents changed: the server owes an upsert (coalescing flag).
            _syncPending = true;
            // Any non-removal cart mutation dismisses a pending undo offer (design D4).
            ClearPendingUndoCore();
            await SyncCartWithServerCoreWithIntentResetAsync();
            NotifyStateChanged();
        });

        return outcome;
    }

    // Sellable stock for the add gate: the product's store stock minus what the cart
    // already reserves for it, floored at 0. Reserved uses the storefront sum
    // convention (CartQuantityMath.SumQuantityFor: unit-type filter, weight carried
    // in Quantity — storefront cart lines have no Weight column), with the
    // crafted-line clamping that helper already owns (bug-issue-48).
    private decimal SellableStockFor(StorefrontProductDto product)
        => Math.Max(0m, product.AvailableStock
            - CartQuantityMath.SumQuantityFor(MutableItems, product.Id, product.UnitType));

    // Affordance correction for a refused add (POS parity, RefreshStockSnapshotOnRefusal
    // on PosCartState): the cart line's Stock snapshot is recorded at add time and, since
    // the gate began refusing over-stock adds, the merge path that used to refresh it can
    // no longer reach a fully-reserved line. The refusal carries the product's CURRENT
    // stock, so record it on the existing line: the quantity and membership stay untouched
    // (a line at or above its refreshed snapshot caps at its current quantity —
    // GetCartLineMax's max() policy — so it keeps rendering, editable and removable), but
    // the stepper's max recomputes against fresh stock.
    // Runs inside the mutation gate; persists and notifies only when the snapshot actually
    // changed, so a refusal with nothing to correct stays a no-op (no write, no OnChange).
    private void RefreshStockSnapshotOnRefusal(StorefrontProductDto product) => RefreshStockSnapshotCore(product);

    // Public seam for the refusal paths that never reach AddItem (task-storefront-
    // snapshot-upfront-paths, the storefront mirror of the POS seam from
    // task-snapshot-refresh-upfront-paths): the weight-entry modal opening with nothing
    // addable left (Confirm disabled for every possible draft) and the product-detail
    // page loading blocked by stock (Agotado branch, or Agregar disabled with the cart
    // reserving everything) hold the freshest stock data their surface has seen and
    // refuse BEFORE the cart can see the product, so the refusal-refresh inside AddItem
    // never fired for a line whose snapshot had gone stale — the stale editing cap
    // (StorefrontCartLines' GetCartLineMax) survived every refusal. Those surfaces call
    // this with the product they just fetched; the same core as the refused add applies
    // it: no line for the product or an already-fresh snapshot is the pinned no-op, a
    // real correction persists and notifies once, and the line keeps its quantity,
    // editability and removability. The catalog card's unit add carries NO separate
    // correction: its predicted refusal still funnels into AddItem (the prediction only
    // chooses the toast), whose refusal-refresh already corrects — a redundant call
    // would always be a post-refresh no-op (the POS quick-add lesson).
    public Task RefreshStockSnapshot(StorefrontProductDto product)
        => RunGatedAsync(() =>
        {
            RefreshStockSnapshotCore(product);
            return Task.CompletedTask;
        });

    // Shared mutation core; must only run while holding the mutation gate (from
    // RunGatedAsync — AddItem's refusal and the public RefreshStockSnapshot both hold it).
    private void RefreshStockSnapshotCore(StorefrontProductDto product)
    {
        var index = MutableItems.FindIndex(i => i.ProductId == product.Id);
        if (index < 0)
        {
            return;
        }

        var item = MutableItems[index];
        if (item.Stock == product.AvailableStock)
        {
            return;
        }

        item.Stock = product.AvailableStock;
        SchedulePersist();
        NotifyStateChanged();
    }

    public async Task RemoveItem(Guid productId)
        => await RunGatedAsync(() => RemoveItemCoreAsync(productId));

    // Shared mutation core; must only run while holding the mutation gate (from RunGatedAsync).
    // Wraps SyncCartWithServerCoreAsync and resets the pending intent (kind + add delta) once
    // the sync core completes — including its 409 conflict resolution, which runs inside the
    // core and must still observe the intent — in a finally so a failed sync cannot leave
    // stale intent behind (OpenSpec 241, task 1.1).
    private async Task SyncCartWithServerCoreWithIntentResetAsync()
    {
        try
        {
            await SyncCartWithServerCoreAsync();
        }
        finally
        {
            _pendingMutation = null;
        }
    }

    // Shared mutation core; must only run while holding the mutation gate (from RunGatedAsync).
    private async Task RemoveItemCoreAsync(Guid productId)
    {
        var existingIndex = MutableItems.FindIndex(i => i.ProductId == productId);
        if (existingIndex >= 0)
        {
            // Capture the undo snapshot BEFORE the line is gone (design D2): the removed
            // item itself is the snapshot. A newer removal replaces any previous offer.
            var removed = MutableItems[existingIndex];
            _pendingUndo = new StorefrontRemovedLineSnapshot(
                removed.ProductId,
                removed.ProductName,
                removed.Quantity,
                removed.UnitType,
                removed.UnitPrice,
                removed.TaxRate);
            MutableItems.RemoveAt(existingIndex);
            // The line is gone: its sync error (if any) must not outlive it.
            _lineErrors.Remove(productId);
            SchedulePersist();
            // Optimistic removal (issue #293 follow-up): the line disappears from the UI
            // immediately; the server sync happens below and reconciles via 409/insufficient-
            // stock feedback if the server disagrees.
            NotifyStateChanged();
            NotifyPendingUndoChanged();
            _pendingMutation = new PendingMutation(CartMutationKind.Remove, ProductId: null, AddDelta: 0);
            // The cart contents changed: the server owes an upsert (coalescing flag).
            _syncPending = true;
            await SyncCartWithServerCoreWithIntentResetAsync();
            NotifyStateChanged();
        }
    }

    // Undo-offer lifecycle helpers; must only run while holding the mutation gate.
    private void ClearPendingUndoCore()
    {
        if (_pendingUndo is null)
            return;

        _pendingUndo = null;
        NotifyPendingUndoChanged();
    }

    public void DismissPendingUndo()
        // Not gated: a bare reference write with no awaits, and the mutation gate is
        // async-only and non-reentrant — blocking on it from a void signature could
        // deadlock the UI thread. Gated mutations clear the snapshot inline instead.
        => ClearPendingUndoCore();

    // task-issue-28: compare-and-clear for the aside's expiry timer. A timer armed
    // for offer X must only ever clear offer X: between the state creating a
    // replacement snapshot (RemoveItemCoreAsync) and the aside re-arming its timer,
    // X's stale expiry can fire — and an ungated clear would discard the brand-new
    // offer. Reference comparison (not record value equality): each removal builds a
    // fresh snapshot instance, and two value-equal snapshots of DIFFERENT removals
    // are different offers.
    public void DismissPendingUndo(StorefrontRemovedLineSnapshot expected)
    {
        if (_pendingUndo is null || !ReferenceEquals(_pendingUndo, expected))
            return;

        ClearPendingUndoCore();
    }

    public async Task UndoRemoveAsync()
        => await RunGatedAsync(UndoRemoveCoreAsync);

    // Restore core; must only run while holding the mutation gate (from RunGatedAsync),
    // so an undo arriving while another mutation's server sync is in flight is serialized
    // behind it like any other mutation (design: "Undo during an in-flight sync").
    private async Task UndoRemoveCoreAsync()
    {
        if (_pendingUndo is not { } snapshot)
            return;

        // Optimistic restore first (issue #293 follow-up: the line must reappear
        // instantly). The snapshot's own values render the line; server round-trips
        // (re-price lookup + upsert) happen afterwards and reconcile in place.
        var existingIndex = MutableItems.FindIndex(i => i.ProductId == snapshot.ProductId);
        if (existingIndex >= 0)
        {
            // The product found its way back into the cart: undo merges the removed
            // quantity on top instead of duplicating the line. Saturating add: a
            // crafted near-MaxValue quantity must not throw (bug-issue-48 class).
            MutableItems[existingIndex].Quantity = SaturatingMath.Add(MutableItems[existingIndex].Quantity, snapshot.Quantity);
        }
        else
        {
            MutableItems.Add(new CartItem
            {
                ProductId = snapshot.ProductId,
                ProductName = snapshot.ProductName,
                UnitType = snapshot.UnitType,
                UnitPrice = snapshot.UnitPrice,
                TaxRate = snapshot.TaxRate,
                Quantity = snapshot.Quantity
            });
        }

        SchedulePersist();
        // The offer is consumed: restoring IS the customer acting on it. Clearing before
        // the notification keeps observers consistent with the cart contents.
        ClearPendingUndoCore();
        NotifyStateChanged();

        // Re-price from the current product when the catalog still resolves it (design
        // risk mitigation: the snapshot's price may be stale after a repricing) — but
        // keep the snapshot's quantity/unit. A failed or absent lookup keeps the
        // snapshot values, so an off-catalog line still restores.
        StorefrontProductDto? product = null;
        try
        {
            var result = await _storefrontService.GetStorefrontProductAsync(snapshot.ProductId, _subdomain, CancellationToken.None);
            product = result.Data;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not refresh product {ProductId} for undo restore; using snapshot values.", snapshot.ProductId);
        }

        if (product is { } fresh)
        {
            existingIndex = MutableItems.FindIndex(i => i.ProductId == snapshot.ProductId);
            if (existingIndex >= 0)
            {
                var line = MutableItems[existingIndex];
                // Reconcile only real changes: notifying unconditionally re-renders the
                // cart seconds after the restore when nothing moved, which reads as a
                // spurious "refresh" (issue #293 follow-up).
                if (line.ProductName != fresh.Name || line.Barcode != fresh.Barcode
                    || line.UnitPrice != fresh.Price || line.TaxRate != fresh.TaxRate
                    || line.Stock != fresh.AvailableStock)
                {
                    line.ProductName = fresh.Name;
                    line.Barcode = fresh.Barcode;
                    line.UnitPrice = fresh.Price;
                    line.TaxRate = fresh.TaxRate;
                    line.Stock = fresh.AvailableStock;
                    SchedulePersist();
                    NotifyStateChanged();
                }
            }
        }

        // Reuse the Add intent: the restored quantity is the delta this mutation adds,
        // so the existing 409/insufficient-stock conflict handling applies unchanged.
        _pendingMutation = new PendingMutation(CartMutationKind.Add, snapshot.ProductId, snapshot.Quantity);
        // The cart contents changed: the server owes an upsert (coalescing flag).
        _syncPending = true;
        await SyncCartWithServerCoreWithIntentResetAsync();
        NotifyStateChanged();
    }

    // Quantities are intentionally NOT clamped client-side in the storefront. The
    // authoritative overselling gates are server-side: CartService upsert validation
    // (SyncCartWithServer) and SaleService fulfillment enforcement at checkout.
    public async Task UpdateQuantity(Guid productId, decimal quantity)
        => await RunGatedAsync(() => UpdateQuantityCoreAsync(productId, quantity));

    public async Task ApplyServerQuantity(Guid productId)
        => await RunGatedAsync(() => ApplyServerQuantityCoreAsync(productId));

    // Shared mutation core; must only run while holding the mutation gate. Removes via
    // RemoveItemCoreAsync — the public RemoveItem would re-enter the gate and deadlock.
    private async Task UpdateQuantityCoreAsync(Guid productId, decimal quantity)
    {
        if (quantity <= 0)
        {
            await RemoveItemCoreAsync(productId);
            return;
        }

        var existingIndex = MutableItems.FindIndex(i => i.ProductId == productId);
        if (existingIndex >= 0)
        {
            var item = MutableItems[existingIndex];
            item.Quantity = quantity;
            // The buyer changed the quantity: any prior sync error for this line is stale.
            _lineErrors.Remove(productId);
            SchedulePersist();
            _pendingMutation = new PendingMutation(CartMutationKind.Update, productId, AddDelta: 0);
            // The cart contents changed: the server owes an upsert (coalescing flag).
            _syncPending = true;
            // Any non-removal cart mutation dismisses a pending undo offer (design D4).
            ClearPendingUndoCore();
            await SyncCartWithServerCoreWithIntentResetAsync();
            NotifyStateChanged();
        }
    }

    // Recovery action for a line error (spec: "Adjust to available stock"): set the line
    // to the server-known quantity — or the locally-known available stock when the server
    // did not report one — and clear the error. Must only run under the mutation gate.
    private async Task ApplyServerQuantityCoreAsync(Guid productId)
    {
        if (!_lineErrors.TryGetValue(productId, out var error))
            return;

        var existingIndex = MutableItems.FindIndex(i => i.ProductId == productId);
        if (existingIndex < 0)
        {
            // Line already gone (e.g. removed from another flow): just drop the error.
            _lineErrors.Remove(productId);
            return;
        }

        var targetQuantity = error.ServerQuantity ?? MutableItems[existingIndex].Stock;
        if (targetQuantity is not > 0)
            return;

        MutableItems[existingIndex].Quantity = targetQuantity;
        _lineErrors.Remove(productId);
        SchedulePersist();
        _pendingMutation = new PendingMutation(CartMutationKind.Update, productId, AddDelta: 0);
        // The cart contents changed: the server owes an upsert (coalescing flag).
        _syncPending = true;
        // Any non-removal cart mutation dismisses a pending undo offer (design D4).
        ClearPendingUndoCore();
        await SyncCartWithServerCoreWithIntentResetAsync();
        NotifyStateChanged();
    }

    public async Task ClearCart()
    {
        await RunGatedAsync(async () =>
        {
            MutableItems.Clear();
            _lineErrors.Clear();
            SchedulePersist();
            _pendingMutation = new PendingMutation(CartMutationKind.Clear, ProductId: null, AddDelta: 0);
            // The cart was emptied wholesale: the server owes the empty-cart sync
            // (delete when an identity exists) — coalescing flag.
            _syncPending = true;
            // Any non-removal cart mutation dismisses a pending undo offer: a stale
            // single-line undo offer would restore one line out of many (design D4).
            ClearPendingUndoCore();
            await SyncCartWithServerCoreWithIntentResetAsync();
            NotifyStateChanged();
        });
    }

    // bug-issue-58: order creation consumes (removes) the server cart as part of its
    // transaction, so the checkout's post-order cleanup must not issue a DELETE — it
    // could only ever 404 (the smoke's "404 posterior al eliminar el carrito"). This
    // clears local state and the server-cart identity without touching the network.
    public async Task ClearCartAfterOrder()
    {
        await RunGatedAsync(() =>
        {
            MutableItems.Clear();
            _lineErrors.Clear();
            _cartError = null;
            SchedulePersist();
            _currentCartId = null;
            _deletePending = false;
            _pendingMutation = null;
            // The server cart was consumed by order creation and the local state now
            // mirrors that (nothing on either side): nothing is unsynced (coalescing
            // flag), so a later bare sync cannot resurrect a delete of the consumed cart.
            _syncPending = false;
            // The cart was emptied wholesale: a stale single-line undo offer would
            // restore one line out of many (design D4: other mutations dismiss it).
            ClearPendingUndoCore();
            NotifyStateChanged();
            return Task.CompletedTask;
        });
    }

    // Display-level money sums saturate instead of throwing (bug-issue-48 class,
    // CartQuantityMath/SaturatingMath pattern): lines hydrate from localStorage — the
    // load filter above drops non-positive quantities and negative prices but not
    // extreme magnitudes — so crafted UnitPrice/Quantity/TaxRate must not crash the
    // totals, and negative per-line results floor at 0. Server remains authoritative
    // for money.
    private static decimal LineAmount(CartItem i) => SaturatingMath.Multiply(i.UnitPrice, i.Quantity);

    public decimal GetSubTotal() =>
        RoundMoney(SaturatingMath.Sum(MutableItems.Select(LineAmount)));

    // Tax kill-switch (task-flag-disable-taxes): with Features:Taxes:Enabled off the
    // server charges no IVA on new carts, so the storefront must not display one.
    public bool AreTaxesEnabled => _featureFlags.AreTaxesEnabled;

    public decimal GetTaxTotal() =>
        AreTaxesEnabled
            ? RoundMoney(SaturatingMath.Sum(MutableItems.Select(i => SaturatingMath.Multiply(LineAmount(i), i.TaxRate))))
            : 0m;

    // Effective-rate helper for storefront line display (task-flag-disable-taxes):
    // StorefrontCartLines shows UnitPrice * Quantity * (1 + TaxRate); with taxes
    // disabled the tax term drops, so a line's displayed price can never disagree
    // with the gated GetTaxTotal() above. StorefrontCartLines mirrors this formula
    // (it receives only the line, not the state).
    public decimal GetEffectiveLineAmount(CartItem item) =>
        RoundMoney(AreTaxesEnabled
            ? SaturatingMath.Add(LineAmount(item), SaturatingMath.Multiply(LineAmount(item), item.TaxRate))
            : LineAmount(item));

    public decimal GetTotal() => RoundMoney(SaturatingMath.Add(GetSubTotal(), GetTaxTotal()));

    public async Task SyncCartWithServer()
        => await RunGatedAsync(SyncCartWithServerCoreAsync);

    // Shared mutation core; must only run while holding the mutation gate (from RunGatedAsync).
    // The public SyncCartWithServer is itself gated, and internal callers (AddItem, RemoveItem,
    // UpdateQuantity, ClearCart) already hold the gate — they must use this core, not the public
    // entry, or the non-reentrant gate would deadlock. Wraps the sync lifecycle in the IsSyncing
    // flag (OpenSpec add-storefront-cart-add-feedback-and-sync-status, task 2.1): true around the
    // whole cycle, false on completion — success, failure, or early return (try/finally).
    //
    // Coalescing gate (task-coalesce-storefront-cart-sync-upserts-on-add): a sync with NO
    // unsynced changes is a logged no-op, decided BEFORE SetSyncing so an already-aligned
    // cart never raises the "Guardando…" indicator or an OnChange storm. Because the caller
    // holds the mutation gate, this decision is made after any previously-queued sync fully
    // completed — which is what makes the checkout submit safe without its own upsert: by
    // the time a bare sync runs, either the in-flight upsert already carried the current
    // payload (flag clear → skip → the order POST leaves with nothing in flight) or a real
    // failure/second mutation left the flag set (the real upsert runs and is awaited).
    // Mutation-driven syncs always pass: every mutation sets _syncPending before entering.
    private async Task SyncCartWithServerCoreAsync()
    {
        if (!_syncPending)
        {
            _logger.LogDebug("Cart sync skipped: no unsynced changes since the last aligned outcome");
            return;
        }

        SetSyncing(true);
        try
        {
            await SyncCartWithServerCoreInternalAsync();
        }
        finally
        {
            SetSyncing(false);
        }
    }

    // Client-side grid pre-validation (task-client-side-quantity-step-pre-validation-in-cart,
    // realigned to the 2-decimal weight grid by task-align-weight-quantities-to-two-decimals):
    // quantities that reach the sync from persisted localStorage or non-stepper paths can be
    // off the canonical grid (CartItem.QuantityGridFor), and the server then rejects the whole
    // upsert — a wasted round trip for an obviously-correctable value. Snap off-grid lines to
    // the nearest grid point BEFORE the upsert (same away-from-zero convention as the quantity
    // stepper), so the payload leaves with a quantity the server accepts; the server's
    // validation stays authoritative and its ProblemDetails detail remains the fallback for
    // anything still rejected (e.g. a stock snapshot that is itself off-grid). A quantity
    // below half the grid unit (0.005 kg for weight) has no on-grid representation: the line
    // is dropped, mirroring the load filter's discard of non-positive quantities and the
    // qty ≤ 0 removal convention. Must only run while holding the mutation gate, from the sync
    // core — every entry into the core is bracketed by SetSyncing notifications (and mutation
    // callers notify after the core returns), so no extra OnChange is raised here. The pending
    // ADD delta is snapped too: it is re-applied verbatim in a 409 conflict merge, and an
    // off-grid delta would rebuild an off-grid retried payload on top of the refreshed server cart.
    private void SnapOffGridQuantitiesForSync()
    {
        var changed = false;
        for (var i = MutableItems.Count - 1; i >= 0; i--)
        {
            var line = MutableItems[i];
            var snapped = CartItem.SnapToGrid(line.Quantity, line.UnitType);
            if (snapped <= 0)
            {
                MutableItems.RemoveAt(i);
                // The line is gone: its sync error (if any) must not outlive it.
                _lineErrors.Remove(line.ProductId);
                changed = true;
            }
            else if (snapped != line.Quantity)
            {
                line.Quantity = snapped;
                changed = true;
            }
        }

        // task-issue-44: the Kind dispatch below is an exhaustive switch with no default
        // arm on purpose — adding a CartMutationKind breaks compilation until its sync
        // semantics (does its pending delta snap to the quantity grid?) are decided here.
        if (_pendingMutation is { } pending)
        {
            switch (pending.Kind)
            {
                case CartMutationKind.Add when pending.ProductId is { } addProductId && pending.AddDelta > 0:
                    {
                        var addUnitType = MutableItems.FirstOrDefault(i => i.ProductId == addProductId)?.UnitType;
                        var snappedDelta = CartItem.SnapToGrid(pending.AddDelta, addUnitType);
                        if (snappedDelta > 0 && snappedDelta != pending.AddDelta)
                            _pendingMutation = pending with { AddDelta = snappedDelta };
                        break;
                    }

                case CartMutationKind.Add:
                case CartMutationKind.Update:
                case CartMutationKind.Remove:
                case CartMutationKind.Clear:
                    break;
            }
        }

        if (changed)
            SchedulePersist();
    }

    // Sync body behind SyncCartWithServerCoreAsync; recursive paths (404 re-create retry,
    // 409-conflict retry) re-enter THIS method, not the wrapper, so the IsSyncing flag is
    // toggled exactly once per sync cycle. Must only run while holding the mutation gate.
    private async Task SyncCartWithServerCoreInternalAsync()
    {
        // Grid pre-validation runs before anything else so even the empty-cart branch
        // below sees the post-snap state (an all-sub-grid cart collapses to empty).
        SnapOffGridQuantitiesForSync();

        SchedulePersist();

        // Issue #45: while a CartPolicy 429 backoff window is open, every sync path is
        // suppressed — the local mutation (or pending delete) is kept and retried by the
        // NEXT mutation after the window; the surfaced cart-level rate-limit error stays
        // until a post-window sync actually succeeds. Checked after SchedulePersist so
        // local persistence keeps working during the window.
        if (_rateLimitedUntil is { } rateLimitedUntil)
        {
            var now = _timeProvider.GetUtcNow();
            if (now < rateLimitedUntil)
            {
                _logger.LogDebug(
                    "Cart sync suppressed by CartPolicy rate limit for {Seconds}s more",
                    Math.Ceiling((rateLimitedUntil - now).TotalSeconds));
                return;
            }

            _rateLimitedUntil = null;
        }

        if (MutableItems.Count == 0)
        {
            if (!_currentCartId.HasValue)
            {
                // Nothing local and no server identity: the two sides are aligned
                // (there is no server cart to delete or create), so the coalescing
                // flag can settle — a later bare sync skips instead of re-reaching
                // this branch.
                _syncPending = false;
                return;
            }

            // OpenSpec 241/F4, task 2.1: a failed empty-cart delete keeps _currentCartId as
            // the retry handle; _deletePending only gates the retry log — the retry itself
            // is driven by the retained id plus an empty cart, one attempt per sync.
            var isRetry = _deletePending;
            try
            {
                if (isRetry)
                    _logger.LogInformation("Retrying pending server-cart delete for cart {CartId}", _currentCartId);

                await _storefrontService.DeleteCartAsync(_currentCartId.Value, _subdomain);
                _currentCartId = null;
                _deletePending = false;
                // Confirmed delete: any cart-level sync error is resolved.
                _cartError = null;
                // Confirmed delete also aligns the two sides (coalescing flag).
                _syncPending = false;
            }
            catch (ApiException ex) when (ex.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
            {
                // 404: the cart no longer exists server-side — a confirmed delete
                // outcome (mirrors the upsert path's definitive-404 treatment), so the
                // identity is released instead of looping a pending retry forever.
                _logger.LogWarning(ex, "Server cart {CartId} already deleted (404); releasing identity.", _currentCartId);
                _currentCartId = null;
                _deletePending = false;
                // A confirmed not-found is an aligned outcome too: the server holds no
                // cart and the local cart is empty (coalescing flag).
                _syncPending = false;
            }
            catch (ApiException ex) when (TryGetCartRateLimitDelay(ex, _timeProvider.GetUtcNow(), out var deleteDelay))
            {
                // Issue #45: the delete was rejected by the CartPolicy rate limiter with
                // Retry-After — arm the backoff window and surface the paced-retry
                // message instead of the generic sync-failed one.
                ApplyRateLimitBackoff(deleteDelay);
            }
            catch (Exception ex)
            {
                // Identity intentionally retained as the retry handle (task 2.1 retries
                // the delete on the next empty-cart sync).
                _deletePending = true;
                _logger.LogWarning(ex, "Error clearing cart on the server; delete retry pending for cart {CartId}", _currentCartId);
                // No single line applies to an empty-cart delete failure: surface it at
                // cart level ("Generic sync failure", OpenSpec add-storefront-cart-line-
                // remove-and-sync-errors). LogWarning above stays.
                _cartError = new CartLineError(
                    Code: "cart-sync-failed",
                    DisplayMessage: BuildGenericSyncFailedMessage(CartSyncFailedMessage, ex),
                    ServerQuantity: null);
            }

            return;
        }

        try
        {
            await UpsertLocalItemsAsync();
        }
        catch (ApiException ex) when (_currentCartId.HasValue && ex.StatusCode == (int)System.Net.HttpStatusCode.Conflict)
        {
            // Version conflict (the server cart's xmin moved under us, error "cart-upsert-
            // optimistic-concurrency" → HTTP 409): resolve per design D3. Everything below
            // still runs under the mutation gate held by the caller.
            await ResolveConflictWithServerAsync();
        }
        catch (ApiException ex) when (_currentCartId.HasValue && ex.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
        {
            _logger.LogWarning(ex, "Server cart {CartId} not found, clearing and retrying.", _currentCartId);
            _currentCartId = null;
            _deletePending = false;
            await SyncCartWithServerCoreInternalAsync();
            return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error syncing cart with the server");
            RecordLineErrorFromSyncFailure(ex);
        }
    }

    // Attributes a swallowed non-409 sync failure to a cart line so the UI can render
    // the per-line inline banner (design D1/D2). task-issue-33: the attributed line is
    // the one the SERVER named in the rejection's productId metadata when present —
    // the upsert carries the whole cart, so the first failing line need not be the one
    // this mutation touched — falling back to the pending mutation's line for rejections
    // without the extension. The LogWarning above is intentionally kept — this only
    // adds UI state on top of the existing observability. Failures with no resolvable
    // line (bare sync, remove/clear, empty-cart delete) set the cart-level CartError
    // instead ("Generic sync failure").
    private void RecordLineErrorFromSyncFailure(Exception ex)
    {
        // Issue #45: a 429 carrying a usable Retry-After is not a per-line failure — it
        // is the CartPolicy limiter rejecting the WHOLE upsert. Arm the backoff window
        // and surface the paced-retry message at cart level. A 429 without Retry-After
        // (or with an unparseable one) keeps the existing generic paths below.
        if (ex is ApiException rateLimitException
            && TryGetCartRateLimitDelay(rateLimitException, _timeProvider.GetUtcNow(), out var rateLimitDelay))
        {
            ApplyRateLimitBackoff(rateLimitDelay);
            return;
        }

        // task-issue-44: exhaustive by Kind with no default arm — a new CartMutationKind
        // must decide which line a non-409 failure blames (or that no single line does).
        Guid? pendingProductId = _pendingMutation is { } pending
            ? pending.Kind switch
            {
                CartMutationKind.Add or CartMutationKind.Update => pending.ProductId,
                CartMutationKind.Remove or CartMutationKind.Clear => null,
            }
            : null;

        // Classify by the structured ProblemDetails extension code (design D2): the
        // API returns stock rejections as 400 + ProblemDetails with code/productId/
        // availableQuantity/requestedQuantity. Uncoded errors fall through to the
        // generic rejection handling below.
        string? code = null;
        decimal? serverAvailableQuantity = null;
        decimal? serverRequestedQuantity = null;
        Guid? rejectedProductId = null;
        string? serverDetail = null;
        if (ex is ApiException apiException && apiException.TryGetProblemDetails(out var problemDetails)
            && problemDetails?.Extensions is { } extensions)
        {
            if (extensions.TryGetValue(CartErrorCodes.CodeKey, out var codeElement)
                && codeElement.ValueKind == JsonValueKind.String)
            {
                code = codeElement.GetString();
            }

            if (extensions.TryGetValue(CartSyncErrorMetadata.AvailableQuantity, out var quantityElement)
                && quantityElement.ValueKind == JsonValueKind.Number
                && quantityElement.TryGetDecimal(out var quantity))
            {
                serverAvailableQuantity = quantity;
            }

            // task-issue-33: consume the rejection's productId — the identity of the
            // line the SERVER rejected, resolved below in preference over the pending
            // mutation's product. Every defensive parse failure (missing or mistyped
            // key) leaves the pending-line fallback in charge.
            if (extensions.TryGetValue(CartSyncErrorMetadata.ProductId, out var rejectedProductElement)
                && rejectedProductElement.ValueKind == JsonValueKind.String
                && Guid.TryParse(rejectedProductElement.GetString(), out var parsedRejectedProduct))
            {
                rejectedProductId = parsedRejectedProduct;
            }

            // task-issue-33: consume requestedQuantity so the insufficient-stock copy
            // can say what the buyer asked for ("pediste X") next to what remains.
            if (extensions.TryGetValue(CartSyncErrorMetadata.RequestedQuantity, out var requestedQuantityElement)
                && requestedQuantityElement.ValueKind == JsonValueKind.Number
                && requestedQuantityElement.TryGetDecimal(out var requestedQuantity))
            {
                serverRequestedQuantity = requestedQuantity;
            }

            // Issue #50: for errors WITHOUT a known code, the server's ProblemDetails
            // "detail" (e.g. "Invalid quantity for X: multiples of 0.5 only.") is the
            // only user-useful explanation — surface it (sanitized) instead of the
            // generic message. Coded errors keep their dedicated Spanish messages;
            // classification itself stays code-based (no message substring matching).
            serverDetail = SanitizeServerDetail(problemDetails.Detail);
        }

        // task-issue-33: prefer the server-named line over the pending mutation's
        // product. A stale localStorage line whose stock shrank can fail the upsert
        // while the buyer edits a different, in-stock product — blaming the mutated
        // line would point the customer (and the adjust/remove recovery actions) at
        // a line the server accepted. Rejections without the productId extension
        // (legacy payloads, transport failures) keep the pending-line attribution.
        var line = (rejectedProductId is { } rejected
                ? MutableItems.FirstOrDefault(i => i.ProductId == rejected)
                : null)
            ?? MutableItems.FirstOrDefault(i => i.ProductId == pendingProductId);
        if (line is null)
        {
            _cartError = new CartLineError(
                Code: "cart-sync-failed",
                DisplayMessage: CartSyncFailedMessage,
                ServerQuantity: null);
            return;
        }

        var insufficientStock = code == CartErrorCodes.InsufficientStock;

        // Structured line-cap rejection (issue #47): the server refused the whole
        // upsert because the cart exceeds its per-request line cap. Surface a clear
        // message instead of the generic "sync failed" one; no per-line quantity
        // applies, so the adjust-to-stock recovery action must not be offered.
        if (code == CartErrorCodes.TooManyLines)
        {
            _lineErrors[line.ProductId] = new CartLineError(
                Code: CartErrorCodes.TooManyLines,
                DisplayMessage: "El carrito tiene demasiados productos. Elimina algunas líneas e inténtalo de nuevo.",
                ServerQuantity: null);
            return;
        }

        // Structured per-line quantity-cap rejection (issue #46): the server refused
        // the whole upsert because a line's quantity exceeds the per-line cap. Surface
        // a clear message; no server quantity applies, so the adjust-to-stock recovery
        // action must not be offered.
        if (code == CartErrorCodes.QuantityTooLarge)
        {
            _lineErrors[line.ProductId] = new CartLineError(
                Code: CartErrorCodes.QuantityTooLarge,
                DisplayMessage: "La cantidad solicitada supera el máximo permitido por producto. Reduce la cantidad e inténtalo de nuevo.",
                ServerQuantity: null);
            return;
        }

        // A server-reported 0 is honored as-is: no adjust action (ServerQuantity
        // stays null), the generic message applies.
        // task-issue-32: the server reports min(available, requested) — the adjust-to
        // value, never a raw live-stock readout. The rejection only fires when
        // requested > available, so the reported value always equals the stock the
        // line can be adjusted to: the "pediste X, solo quedan Y" copy stays true
        // (Y = min = available) and ApplyServerQuantity's retry succeeds.
        var available = insufficientStock ? serverAvailableQuantity : null;
        _lineErrors[line.ProductId] = new CartLineError(
            Code: insufficientStock ? CartErrorCodes.InsufficientStock : "cart-sync-failed",
            DisplayMessage: insufficientStock
                ? available is > 0
                    ? BuildInsufficientStockMessage(available.Value, serverRequestedQuantity)
                    : "No hay suficiente stock disponible para este producto."
                : BuildGenericSyncFailedMessage("No se pudo guardar el carrito. Vuelve a intentarlo.", ex, serverDetail),
            ServerQuantity: available is > 0 ? available : null);
    }

    // task-issue-33: requestedQuantity (when the server reports it) upgrades the
    // insufficient-stock copy from a bare remaining count to "you asked for X, only
    // Y remain" — the buyer learns the request was understood, not lost. Weight
    // quantities format through the shared step-aware formatter (e.g. "1,5").
    private static string BuildInsufficientStockMessage(decimal available, decimal? requestedQuantity)
        => requestedQuantity is > 0
            ? $"No hay suficiente stock disponible: pediste {Formatting.FormatQuantityValue(requestedQuantity.Value)} y solo quedan {Formatting.FormatQuantityValue(available)} unidades."
            : $"No hay suficiente stock disponible: solo quedan {Formatting.FormatQuantityValue(available)} unidades.";

    // Issue #50: generic/uncoded sync failures surface the server's ProblemDetails
    // "detail" (trimmed, whitespace-collapsed, length-capped) so the user sees WHY the
    // upsert was rejected (e.g. "multiples of 0.5 only") instead of a bare retry hint.
    // The detail is our own API's trusted content, and the UI renders CartLineError.
    // DisplayMessage as plain text (@-binding, never MarkupString), so it is safe.
    // Falls back to the caller's generic message when no usable detail is present.
    private static string BuildGenericSyncFailedMessage(
        string fallbackMessage,
        Exception ex,
        string? serverDetail = null)
    {
        var detail = serverDetail ?? SanitizeServerDetail(
            ex is ApiException apiException
            && apiException.TryGetProblemDetails(out var problemDetails)
                ? problemDetails?.Detail
                : null);

        return string.IsNullOrEmpty(detail)
            ? fallbackMessage
            : $"No se pudo guardar el carrito: {detail}";
    }

    private static string? SanitizeServerDetail(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail))
            return null;

        var collapsed = string.Join(' ', detail.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (collapsed.Length is 0)
            return null;

        return collapsed.Length <= MaxServerDetailLength
            ? collapsed
            : collapsed[..MaxServerDetailLength].TrimEnd() + "…";
    }

    private const int MaxServerDetailLength = 300;

    // Issue #45: a 429 from the CartPolicy limiter only counts as a paced-retry signal
    // when it carries a usable Retry-After (the API writes integer seconds, but the
    // HTTP-date form is honored too). Any other status — or a 429 without the header —
    // returns false and stays on the pre-existing generic failure paths.
    private static bool TryGetCartRateLimitDelay(ApiException ex, DateTimeOffset now, out TimeSpan delay)
    {
        delay = TimeSpan.Zero;
        if (ex.StatusCode != (int)System.Net.HttpStatusCode.TooManyRequests)
            return false;

        var raw = ex.RetryAfter;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        if (int.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
        {
            if (seconds <= 0)
                return false;

            delay = TimeSpan.FromSeconds(seconds);
            return true;
        }

        if (DateTimeOffset.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var retryAt))
        {
            delay = retryAt - now;
            return delay > TimeSpan.Zero;
        }

        return false;
    }

    // Arms the CartPolicy backoff window and surfaces the cart-level rate-limit error.
    // Must only run while holding the mutation gate (both call sites do: the upsert
    // failure classifier and the empty-cart delete catch).
    private void ApplyRateLimitBackoff(TimeSpan delay)
    {
        _rateLimitedUntil = _timeProvider.GetUtcNow() + delay;
        var seconds = (int)Math.Ceiling(delay.TotalSeconds);
        _logger.LogWarning(
            "Cart sync rate-limited (429); suppressing sync retries for {Seconds}s per Retry-After",
            seconds);
        _cartError = new CartLineError(
            Code: CartRateLimitedCode,
            DisplayMessage: $"Demasiadas solicitudes. Vuelve a intentarlo en {seconds} segundos.",
            ServerQuantity: null);
    }

    private async Task<PublicCartDto> UpsertAsync()
        => string.IsNullOrEmpty(_customerAccessToken)
            ? await _storefrontService.CreateOrUpdateCartAsync(BuildUpsertRequest(), _subdomain)
            : await _storefrontService.CreateOrUpdateCartAsCustomerAsync(BuildUpsertRequest(), _customerAccessToken, _subdomain);

    // One upsert of the current local items; runs under the gate. Updates the server cart
    // identity from the response and re-persists so the stored snapshot is the last write.
    private async Task UpsertLocalItemsAsync()
    {
        var cart = await UpsertAsync();
        _currentCartId = cart.Id;
        // A successful upsert means the cart lives again; drop any stale pending-delete
        // flag so the next empty-cart sync doesn't log a spurious retry for this cart.
        _deletePending = false;
        // Every line just synced successfully: no line error can survive this outcome.
        _lineErrors.Clear();
        // A successful upsert also resolves any cart-level sync error.
        _cartError = null;
        // The payload left with the current token context: local and server are aligned,
        // so a bare sync can skip until the next mutation (coalescing flag).
        _syncPending = false;
        SchedulePersist();
    }

    private CreateOrUpdateCartRequest BuildUpsertRequest() => new()
    {
        CartId = _currentCartId,
        Items = MutableItems.Select(i => new CartLineRequest
        {
            ProductId = i.ProductId,
            Quantity = i.Quantity
        }).ToList()
    };

    // Design D3 conflict resolution, intent-aware (OpenSpec 241); must only run while
    // holding the mutation gate. Bounded to exactly one retry: refresh the server's
    // authoritative cart, re-apply the pending mutation per its intent kind, retry the
    // upsert once. Add re-applies only the quantity this call added (delta) — the refresh
    // follows the failed upsert, so the server snapshot already contains every previously
    // synced line and re-adding whole local lines would double-count. Update/Remove/Clear
    // are absolute: the visitor's local state IS the retried payload (no additive
    // re-apply, so no over-count or resurrection of removed lines). A null intent
    // (a conflict during a bare/intent-less sync via the public SyncCartWithServer,
    // which leaves _pendingMutation null) is also absolute
    // by the same fall-through: the unmodified local state is adopted verbatim as the
    // retried payload — deliberate, since a bare sync carries no mutation intent of its
    // own and must not invent an additive merge. A second conflict
    // adopts the server's current state and identity (spec: "Conflict persists after
    // retry"); a 404 during the retry re-enters the ordinary re-create path.
    private async Task ResolveConflictWithServerAsync()
    {
        var refreshed = await TryReadServerCartAsync();
        if (refreshed is null)
        {
            // No server truth available (read failed): keep the local intent unsynced; the
            // next mutation re-attempts the whole sync through the ordinary path.
            _logger.LogWarning("Could not refresh server cart after conflict; keeping local cart.");
            return;
        }

        // The resolved list becomes both the displayed cart and the retried payload, so
        // the visitor always sees exactly what was sent to the server.
        // task-issue-44: exhaustive by Kind with no default arm — the compile break for a
        // new CartMutationKind is the value of this collapse: its conflict semantics
        // (additive delta re-apply vs absolute local-state adoption) must be decided here.
        List<CartItem> resolved = _pendingMutation is not { } pending
            ? MutableItems.ToList()
            : pending.Kind switch
            {
                CartMutationKind.Add => MergeServerCartWithLocalItems(
                    MapServerCartItems(refreshed), MutableItems,
                    pending.ProductId, pending.AddDelta),
                // Absolute intent: snapshot the local state (ReplaceItems clears the source
                // list, so the retried payload must not alias it).
                CartMutationKind.Update or CartMutationKind.Remove or CartMutationKind.Clear
                    => MutableItems.ToList(),
            };

        ReplaceItems(resolved);
        SchedulePersist();

        try
        {
            await UpsertLocalItemsAsync();
        }
        catch (ApiException ex) when (ex.StatusCode == (int)System.Net.HttpStatusCode.Conflict)
        {
            // Second conflict: adopt the server's current state. Prefer a fresh read — the
            // pre-retry snapshot may already be behind the write that won the race (the
            // retry upsert invalidated the cart cache, so this read reaches the API).
            // Fall back to the pre-retry snapshot if the fresh read fails.
            var adopted = await TryReadServerCartAsync() ?? refreshed;
            ReplaceItems(MapServerCartItems(adopted));
            _currentCartId = adopted.Id;
            // Adoption IS alignment: the displayed cart is now exactly the server's state
            // (coalescing flag), so a bare sync skips until the next mutation.
            _syncPending = false;
            SchedulePersist();
        }
        catch (ApiException ex) when (ex.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
        {
            // Cart deleted elsewhere between refresh and retry: reuse the ordinary
            // re-create path (identity cleared, core re-run once — no conflict loop here,
            // the recursive core cannot 409 again with a null identity).
            _currentCartId = null;
            _deletePending = false;
            await SyncCartWithServerCoreInternalAsync();
        }
        catch (ApiException ex) when (TryGetCartRateLimitDelay(ex, _timeProvider.GetUtcNow(), out var retryDelay))
        {
            // Issue #45 family (task-intercept-429-in-cart-conflict-retry-path): the
            // RETRY upsert was rejected by the CartPolicy limiter with Retry-After. Route
            // through the same gate as the ordinary upsert path: arm the backoff window
            // and surface the paced-retry message. The merged/resolved list is already
            // the local state (ReplaceItems ran before the retry), so the conflict
            // resolution stays resumable: the next post-window mutation re-upserts the
            // exact same payload. A 429 WITHOUT Retry-After falls through to the generic
            // catch below (log-only, no window), matching the established behavior.
            ApplyRateLimitBackoff(retryDelay);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error re-syncing cart after conflict");
        }
    }

    // Best-effort read of the server's current cart; null when the identity is unknown or
    // the read fails. Production GetCartAsync goes through the query cache (30s stale time)
    // but CreateOrUpdateCartAsync invalidates all "cart"-prefixed entries before every
    // upsert, so a read issued right after a failed upsert always reaches the API.
    private async Task<PublicCartDto?> TryReadServerCartAsync()
    {
        if (!_currentCartId.HasValue)
            return null;

        try
        {
            var result = await _storefrontService.GetCartAsync(_currentCartId.Value, _subdomain);
            return result.Data;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error refreshing server cart {CartId}", _currentCartId);
            return null;
        }
    }

    // Maps server cart lines into local cart items. The server DTO carries the line's
    // unit type (populated from the product by the API), so it is used directly — no
    // client-side catalog lookup — and weight lines keep their exact quantity label
    // even when the product is absent from the client's catalog.
    private List<CartItem> MapServerCartItems(PublicCartDto cart)
    {
        var items = new List<CartItem>(cart.Items.Count);
        foreach (var i in cart.Items)
        {
            items.Add(new CartItem
            {
                ProductId = i.ProductId,
                ProductName = i.ProductName,
                Barcode = i.Barcode,
                UnitPrice = i.UnitPrice,
                TaxRate = i.TaxRate,
                UnitType = i.UnitType,
                Quantity = i.Quantity
            });
        }

        return items;
    }

    // Pure merge used to re-apply an ADD intent on top of the refreshed server cart
    // (design D3, OpenSpec 241 task 2.2). Server lines are authoritative and kept as-is;
    // keyed by ProductId, so the result can never contain duplicate product lines. The
    // visitor's pending add is re-applied as a DELTA: only the product this AddItem call
    // touched (deltaProductId) gets addedQuantityDelta added to its server line, or its
    // line appended when the server lacks that product. Other local lines are appended
    // only when missing from the server snapshot (no additive re-apply — that earlier
    // whole-line additive merge, flagged for review, double-counted pre-synced lines and
    // could over-count or resurrect lines for absolute-intent mutations, which now bypass
    // this merge entirely; ResolveConflictWithServerAsync adopts their absolute state).
    private static List<CartItem> MergeServerCartWithLocalItems(
        IReadOnlyList<CartItem> serverItems,
        IReadOnlyList<CartItem> localItems,
        Guid? deltaProductId,
        decimal addedQuantityDelta)
    {
        var merged = new List<CartItem>(serverItems.Count + localItems.Count);
        var indexByProduct = new Dictionary<Guid, CartItem>();

        foreach (var serverItem in serverItems)
        {
            if (indexByProduct.TryAdd(serverItem.ProductId, serverItem))
                merged.Add(serverItem);
        }

        foreach (var localItem in localItems)
        {
            if (localItem.ProductId == deltaProductId)
            {
                if (indexByProduct.TryGetValue(localItem.ProductId, out var serverLine))
                {
                    // Saturating add: the local delta can be a crafted near-MaxValue
                    // quantity (bug-issue-48 class).
                    serverLine.Quantity = SaturatingMath.Add(serverLine.Quantity, addedQuantityDelta);
                }
                else
                {
                    indexByProduct[localItem.ProductId] = localItem;
                    merged.Add(localItem);
                }
            }
            else if (!indexByProduct.ContainsKey(localItem.ProductId))
            {
                // Pre-existing local line missing from the server snapshot (e.g. its
                // earlier sync was lost to this same conflict): keep it, without any
                // additive re-apply — a line the server already has is authoritative.
                indexByProduct[localItem.ProductId] = localItem;
                merged.Add(localItem);
            }
        }

        return merged;
    }

    // Swaps the in-memory cart contents wholesale (conflict resolution paths only; ordinary
    // mutations edit lines in place). Must run under the mutation gate.
    private void ReplaceItems(IEnumerable<CartItem> items)
    {
        MutableItems.Clear();
        MutableItems.AddRange(items);
    }

    protected override async Task PersistAsync()
    {
        if (string.IsNullOrEmpty(_subdomain))
            return;

        if (MutableItems.Count == 0)
        {
            await Storage.RemoveItemAsync(StorageKey);
            return;
        }

        var data = new StorefrontCartData
        {
            Items = MutableItems.Select(i => new StorefrontCartItemData
            {
                ProductId = i.ProductId.ToString(),
                ProductName = i.ProductName,
                Barcode = i.Barcode,
                UnitPrice = i.UnitPrice,
                TaxRate = i.TaxRate,
                UnitType = i.UnitType,
                Quantity = i.Quantity,
                Stock = i.Stock
            }).ToList()
        };

        await Storage.SetItemAsync(StorageKey, JsonSerializer.Serialize(data));
    }

    private class StorefrontCartData
    {
        public List<StorefrontCartItemData> Items { get; set; } = new();
    }

    private class StorefrontCartItemData
    {
        public string ProductId { get; set; } = string.Empty;
        public string? ProductName { get; set; }
        public string? Barcode { get; set; }
        public decimal? UnitPrice { get; set; }
        public decimal? TaxRate { get; set; }
        public string? UnitType { get; set; }
        public decimal Quantity { get; set; }
        public decimal? Stock { get; set; }
    }
}
