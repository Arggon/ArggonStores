using System.Text.Json;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

public class PosCartState : CartStateBase<CartItem>, ICartState
{
    private const string StorageKey = "pos_cart";

    private readonly ILogger<PosCartState> _logger;
    private readonly IFeatureFlags _featureFlags;

    public int SelectedIndex { get; set; } = -1;

    public PosCartState(LocalStorage storage, ILogger<PosCartState> logger, IFeatureFlags featureFlags, TimeProvider? timeProvider = null) : base(storage, logger, timeProvider)
    {
        _logger = logger;
        _featureFlags = featureFlags;
    }

    public override async Task InitializeAsync()
    {
        // Flush-before-read (design D3): see StorefrontCartState for rationale.
        // Swallow wrapper keeps initialization failure-tolerant (issue #260).
        await FlushPendingPersistAndSwallowAsync();

        await RunGatedAsync(async () =>
        {
            try
            {
                var stored = await Storage.GetItemAsStringAsync(StorageKey);
                if (!string.IsNullOrEmpty(stored))
                {
                    var items = JsonSerializer.Deserialize<List<CartItem>>(stored, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (items != null)
                    {
                        MutableItems.Clear();
                        // Crafted-line load filter (mirror of the storefront drop-on-load
                        // filter in StorefrontCartState.InitializeAsync, task-mirror-
                        // storefront-crafted-line-load-filter-in-poscartstate): POS lines
                        // hydrate from localStorage unvalidated and the checkout sale is the
                        // only server gate. Clearly-invalid lines are dropped SILENTLY — the
                        // same product decision as the storefront (a line with no sellable
                        // representation has no useful "marked invalid" state in the POS;
                        // the operator simply re-adds the product). Dropped: negative price,
                        // non-positive/negative weights (they would render as negative
                        // quantities in Cart.razor and leak into IsAtCap/GetStockCap
                        // comparisons), and quantities that are non-positive or have no
                        // on-grid representation. Crafted MAGNITUDES are clamped to the
                        // shared per-line cap (CartLimits.MaxQuantityPerLine) BEFORE the
                        // grid snap — the snap divides by the 0.01 weight grid, so an
                        // unclamped near-decimal.MaxValue weight overflowed it and aborted
                        // the whole load (bug-pos-hydration-snapto-overflow). Stock is
                        // deliberately NOT clamped at load: this class has no product-catalog
                        // reference at load time and the persisted Stock snapshot is itself
                        // untrusted localStorage — the server sale validation stays
                        // authoritative for stock and every other rejection.
                        foreach (var item in items)
                        {
                            // Storefront parity: a negative unit price renders a negative
                            // line total; drop the line instead of loading it.
                            if (item.UnitPrice < 0)
                                continue;

                            // Grid pre-validation on restore (task-client-side-quantity-step-
                            // pre-validation-in-cart, realigned to the 2-decimal weight grid by
                            // task-align-weight-quantities-to-two-decimals): an off-grid weight
                            // (3+ decimals) stored by an older version or crafted storage
                            // would otherwise survive every local edit untouched and only
                            // fail at checkout. Normalize each surviving line onto the
                            // canonical grid (CartItem.QuantityGridFor) at load; weight lines
                            // snap their Weight (the sale quantity driver — Quantity is a
                            // 1-line placeholder), unit lines snap their Quantity. On-grid
                            // values — including 2-decimal weights, valid under the canonical
                            // rule — are kept exactly as stored.
                            if (item.UnitType == CartItem.UnitTypeWeight)
                            {
                                // A weight line without a strictly positive weight (negative,
                                // zero or null — none of which AddItem/UpdateQuantity ever
                                // persist) has nothing sellable: dropped, mirroring the
                                // storefront load filter's discard of non-positive quantities.
                                if (item.Weight is not > 0)
                                    continue;

                                // Crafted-magnitude clamp BEFORE the snap (bug-pos-hydration-
                                // snapto-overflow, storefront parity with PR #556 /
                                // bug-crafted-cart-hydration-cap): SnapToGrid divides by the
                                // 0.01 weight grid, so a crafted near-decimal.MaxValue weight
                                // overflowed the divide and the outer catch aborted the WHOLE
                                // POS cart load — every line lost, not just the crafted one.
                                // Clamp to the shared per-line cap (CartLimits.MaxQuantityPerLine
                                // — the exact constant the server validates and the storefront
                                // hydrates with, so the three cannot drift) FIRST: the snap can
                                // then no longer overflow, and no restored line renders beyond
                                // what the server accepts on quantity grounds. Chosen over a
                                // per-line skip because this filter's job is to normalize
                                // correctable survivors silently (a skip would also leave
                                // sub-overflow crafted magnitudes like 1e20 in the cart), and
                                // clamping keeps the line editable/removable exactly like the
                                // storefront hydration clamp. Legit carts never change: any
                                // line a server accepts sits at or below the cap and passes
                                // untouched (on-grid values byte-identical). Restored-over-stock
                                // semantics (GetStockCap's max() policy) are untouched — this
                                // bounds only the crafted tail.
                                var clampedWeight = Math.Min(item.Weight.Value, CartLimits.MaxQuantityPerLine);
                                var snappedWeight = CartItem.SnapToGrid(clampedWeight, item.UnitType);
                                if (snappedWeight <= 0)
                                    continue;
                                item.Weight = snappedWeight;
                            }
                            else
                            {
                                // Same clamp-before-snap for unit lines (storefront parity): the
                                // 1-unit grid cannot overflow the divide, but a crafted
                                // decimal.MaxValue Quantity survived the snap verbatim and only
                                // met the server at checkout. Clamp to the shared cap first;
                                // legit carts (whole-unit, stock-bounded) pass unchanged.
                                var clampedQuantity = Math.Min(item.Quantity, CartLimits.MaxQuantityPerLine);
                                var snappedQuantity = CartItem.SnapToGrid(clampedQuantity, item.UnitType);
                                if (snappedQuantity <= 0)
                                    continue;
                                item.Quantity = snappedQuantity;
                            }

                            MutableItems.Add(item);
                        }
                        NotifyStateChanged();
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to load persisted POS cart");
            }
        });
    }

    public async Task<CartAddOutcome> AddItem(ProductDto product, decimal? weight = null, int quantity = 1)
    {
        // Single owner of the available-stock gate (spec pos-stock-validation-081,
        // bug-pos-quick-add-bypasses-stock-gate): every POS add path funnels here, so
        // no call site can add past stock by relying on its own local check. The
        // pre-existing call-site gates (search rows, the scanner, PosAddItemModal's
        // canAdd) stay — they must refuse BEFORE opening a modal or committing a
        // draft — so this is the backstop they fall onto, not a replacement, and no
        // path produces two messages.
        //
        // Refuse (never clamp, never throw) so the caller can render the single
        // existing "Producto sin stock" notice and the page error boundary never sees
        // this condition. Refusing also bounds a line restored from localStorage above
        // the current stock: GetStockCap below still preserves such a line for editing
        // and removal, but it can no longer be grown by re-adding the product.
        var outcome = CartAddOutcome.Added;

        await RunGatedAsync(async () =>
        {
            if (!HasAvailableStock(product))
            {
                outcome = CartAddOutcome.OutOfStock;
                // The refusal is the one moment fresh stock data exists inside the cart
                // state (bug-pos-cart-stepper-cap-above-stock): the quantity is left
                // untouched, but the line's recorded stock snapshot — which GetStockCap,
                // IsAtCap and the input's max attribute are computed from — is refreshed
                // below so the + stepper and the input stop advertising quantities the
                // server rejects. Without this, #519's no-mutation refusal closed the
                // merge path that used to refresh the snapshot, and a restored line
                // whose snapshot went stale-high kept advertising its stale cap forever.
                RefreshStockSnapshotOnRefusal(product);
                return;
            }

            var unitPrice = product.Price;

            if (product.UnitType == CartItem.UnitTypeUnit)
            {
                var existingIndex = MutableItems.FindIndex(i => i.ProductId == product.Id && i.UnitType == CartItem.UnitTypeUnit);
                if (existingIndex >= 0)
                {
                    var item = MutableItems[existingIndex];
                    item.Stock = product.Stock;
                    // GetStockCap is bounded to [0, int.MaxValue], so the cast cannot
                    // overflow; the merge add saturates so a crafted near-MaxValue
                    // Quantity from localStorage cannot throw (bug-issue-48 class).
                    var maxQuantity = (int)GetStockCap(item);
                    var newQuantity = Math.Min(SaturatingMath.Add(item.Quantity, quantity), maxQuantity);
                    item.Quantity = newQuantity;
                    item.LineTotal = CalculateLineTotal(item.UnitPrice, newQuantity);
                    SchedulePersist();
                    NotifyStateChanged();
                    return;
                }
            }
            else if (product.UnitType == "Weight")
            {
                var existingIndex = MutableItems.FindIndex(i => i.ProductId == product.Id && i.UnitType == "Weight");
                if (existingIndex >= 0)
                {
                    var item = MutableItems[existingIndex];
                    item.Stock = product.Stock;
                    // Cap semantics aligned with GetStockCap (Max(existing weight, stock)): if the
                    // line already holds a weight above current stock (legacy/diverged state), the
                    // merge preserves it rather than shrinking it — same policy as UpdateQuantity.
                    // Saturating add: a crafted near-MaxValue Weight must not throw.
                    var newWeight = Math.Min(SaturatingMath.Add(item.Weight ?? 0m, weight ?? 0m), GetStockCap(item));
                    item.Weight = newWeight;
                    item.LineTotal = CalculateLineTotal(item.UnitPrice, newWeight);
                    SchedulePersist();
                    NotifyStateChanged();
                    return;
                }
            }

            var clampedWeight = product.UnitType == "Weight" ? Math.Min(weight ?? 0m, product.Stock) : (decimal?)null;
            var lineQuantity = product.UnitType == "Weight" ? clampedWeight ?? 0m : quantity;

            MutableItems.Add(new CartItem
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Barcode = product.Barcode,
                UnitType = product.UnitType,
                UnitPrice = unitPrice,
                TaxRate = product.TaxRate,
                Quantity = product.UnitType == "Weight" ? 1 : quantity,
                Weight = clampedWeight,
                Stock = product.Stock,
                LineTotal = CalculateLineTotal(unitPrice, lineQuantity)
            });

            SchedulePersist();
            NotifyStateChanged();
        });

        return outcome;
    }

    public async Task SelectNext()
    {
        if (MutableItems.Count == 0)
        {
            SelectedIndex = -1;
            return;
        }
        SelectedIndex = Math.Min(SelectedIndex + 1, MutableItems.Count - 1);
        NotifyStateChanged();
        await Task.Yield();
    }

    public async Task SelectPrevious()
    {
        if (MutableItems.Count == 0)
        {
            SelectedIndex = -1;
            return;
        }
        SelectedIndex = Math.Max(SelectedIndex - 1, -1);
        NotifyStateChanged();
        await Task.Yield();
    }

    public Task RemoveSelected()
    {
        if (SelectedIndex >= 0 && SelectedIndex < MutableItems.Count)
        {
            return RemoveItem(SelectedIndex);
        }
        SelectedIndex = -1;
        NotifyStateChanged();
        return Task.CompletedTask;
    }

    public async Task RemoveItem(int index)
        => await RunGatedAsync(() => RemoveItemCoreAsync(index));

    // Shared mutation core; must only run while holding the mutation gate (from RunGatedAsync).
    private async Task RemoveItemCoreAsync(int index)
    {
        if (index >= 0 && index < MutableItems.Count)
        {
            MutableItems.RemoveAt(index);
            if (SelectedIndex >= MutableItems.Count)
                SelectedIndex = MutableItems.Count - 1;
            SchedulePersist();
            NotifyStateChanged();
        }
    }

    public async Task UpdateQuantity(int index, decimal qty)
        => await RunGatedAsync(() => UpdateQuantityCoreAsync(index, qty));

    // Shared mutation core; must only run while holding the mutation gate. Removes via
    // RemoveItemCoreAsync — the public RemoveItem would re-enter the gate and deadlock.
    private async Task UpdateQuantityCoreAsync(int index, decimal qty)
    {
        if (index < 0 || index >= MutableItems.Count) return;

        if (qty <= 0)
        {
            await RemoveItemCoreAsync(index);
            return;
        }

        var item = MutableItems[index];
        if (item.UnitType == "Weight")
        {
            var maxWeight = GetStockCap(item);
            // Grid pre-validation (task-client-side-quantity-step-pre-validation-in-cart,
            // realigned to the 2-decimal weight grid by task-align-weight-quantities-to-two-decimals):
            // the cart grid's number input commits whatever is typed (the HTML step
            // attribute does not constrain change events), so an off-grid weight with 3+
            // decimals like 1.555 would otherwise be stored and only rejected at checkout
            // by the sale's server validation. Snap the committed weight onto the canonical
            // grid first, then clamp at the stock cap — the same snap-then-clamp convention
            // as the entry modals' stepper. A snap to zero (below half the grid unit,
            // 0.005 kg) falls through to the existing zero-weight removal.
            var newWeight = Math.Min(CartItem.SnapToGrid(qty, item.UnitType), maxWeight);
            if (newWeight <= 0)
            {
                await RemoveItemCoreAsync(index);
                return;
            }
            item.Weight = newWeight;
            item.LineTotal = CalculateLineTotal(item.UnitPrice, newWeight);
        }
        else
        {
            var maxQuantity = (int)GetStockCap(item);
            // Clamp before the cast: qty is a decimal from the UI and a crafted/huge
            // value must saturate at int.MaxValue instead of wrapping (bug-issue-48 class).
            var newQuantity = Math.Min((int)Math.Clamp(qty, 0m, int.MaxValue), maxQuantity);
            if (newQuantity <= 0)
            {
                await RemoveItemCoreAsync(index);
                return;
            }
            item.Quantity = newQuantity;
            item.LineTotal = CalculateLineTotal(item.UnitPrice, newQuantity);
        }

        SchedulePersist();
        NotifyStateChanged();
    }

    public async Task ClearCart()
    {
        await RunGatedAsync(async () =>
        {
            MutableItems.Clear();
            SelectedIndex = -1;
            SchedulePersist();
            NotifyStateChanged();
        });
    }

    // Display-level money sums saturate instead of throwing (bug-issue-48 class,
    // CartQuantityMath/SaturatingMath pattern): POS lines hydrate from localStorage
    // unvalidated, so crafted extreme LineTotal/TaxRate magnitudes must not crash
    // the totals and negative lines floor at 0. Server remains authoritative for money.
    public decimal GetSubTotal() => RoundMoney(SaturatingMath.Sum(MutableItems.Select(i => i.LineTotal)));

    // Tax kill-switch (task-flag-disable-taxes): with Features:Taxes:Enabled off the
    // server charges no IVA on new sales, so the POS totals must not show one either.
    public bool AreTaxesEnabled => _featureFlags.AreTaxesEnabled;

    // Per-line rounding preserved via CalculateLineTotal (now saturating), so
    // legitimate totals are unchanged; only the overflow behavior differs.
    public decimal GetTaxTotal() =>
        AreTaxesEnabled
            ? RoundMoney(SaturatingMath.Sum(MutableItems.Select(i => CalculateLineTotal(i.LineTotal, i.TaxRate))))
            : 0m;

    public decimal GetTotal() => RoundMoney(SaturatingMath.Add(GetSubTotal(), GetTaxTotal()));

    /// <summary>
    /// Sellable-stock gate applied by <see cref="AddItem"/> itself and consulted
    /// directly by the paths that must refuse before touching the cart: the scanner,
    /// and the add-item modal, which applies the same rule itself through
    /// <c>PosAddItemModal.inStock</c>/<c>canAdd</c>. Computed from the product's store
    /// stock minus what the cart already reserves for it via
    /// <see cref="CartQuantityMath"/> and never negative. Unit products are gated to
    /// whole units (floored stock and reservation); weight products to a positive
    /// remaining weight. Spec pos-stock-validation-081 owns this rule for every add path.
    /// </summary>
    public bool HasAvailableStock(ProductDto product)
        => product.UnitType == CartItem.UnitTypeWeight
            ? Math.Max(0m, product.Stock - CartQuantityMath.ReservedWeightFor(MutableItems, product.Id, CartItem.UnitTypeWeight)) > 0
            : Math.Max(0m, Math.Floor(product.Stock) - Math.Floor(CartQuantityMath.ReservedQuantityFor(MutableItems, product.Id, CartItem.UnitTypeUnit))) >= 1;

    // Affordance correction for a refused add (bug-pos-cart-stepper-cap-above-stock):
    // the cart line's Stock snapshot is recorded at add time and, since the gate began
    // refusing fully-reserved adds, could never refresh downward — a restored line with
    // a stale-high snapshot kept advertising a stale cap (input max, enabled + stepper)
    // far above what the server accepts. The refusal carries the product's CURRENT
    // stock, so record it on the existing line: the quantity, line total and membership
    // stay untouched (the line remains editable and removable — the reason GetStockCap's
    // max() policy preserves over-stock lines), but every cap recomputes against fresh
    // stock and the + stepper disables at the line's current quantity. Runs inside the
    // mutation gate; persists and notifies only when the snapshot actually changed, so a
    // refusal with nothing to correct stays the pinned no-op (no write, no OnChange).
    private void RefreshStockSnapshotOnRefusal(ProductDto product) => RefreshStockSnapshotCore(product);

    // Public seam for the refusal paths that never reach AddItem (task-snapshot-
    // refresh-upfront-paths): the blocked search row, the scanner's up-front gate and
    // the add-item modal's availability check all hold freshly fetched stock and gate
    // on it BEFORE the cart can see the product, so #539's refusal-refresh inside
    // AddItem never fired for a line whose snapshot had gone stale — the stale cap
    // (enabled + stepper / input max above what the server accepts) survived every
    // refusal. Those surfaces call this with the product they just fetched; the same
    // core as the refused add applies it: no line for the product or an already-fresh
    // snapshot is the pinned no-op, a real correction persists and notifies once, and
    // the line keeps its quantity, editability and removability.
    public Task RefreshStockSnapshot(ProductDto product)
        => RunGatedAsync(() =>
        {
            RefreshStockSnapshotCore(product);
            return Task.CompletedTask;
        });

    // Shared mutation core; must only run while holding the mutation gate (from
    // RunGatedAsync — AddItem's refusal and the public RefreshStockSnapshot both hold it).
    private void RefreshStockSnapshotCore(ProductDto product)
    {
        var index = MutableItems.FindIndex(i => i.ProductId == product.Id && i.UnitType == product.UnitType);
        if (index < 0)
        {
            return;
        }

        var item = MutableItems[index];
        if (item.Stock == product.Stock)
        {
            return;
        }

        item.Stock = product.Stock;
        SchedulePersist();
        NotifyStateChanged();
    }

    // Crafted-localStorage guard (bug-issue-48 class): Stock/Quantity/Weight hydrate
    // from localStorage unvalidated. Clamp the decimal into int range before the
    // floor/cast (same precedent as PosAddItemModal's unit mode), floor negatives at 0, and bound
    // the unit cap to int.MaxValue so callers' (int) casts cannot overflow.
    //
    // Cap policy (spec pos-stock-validation-081, bug-pos-cart-stepper-cap-above-stock):
    // the cap is max(line quantity, stock snapshot) — a normal line caps at its stock
    // snapshot, and a line already at or above its snapshot (restored diverged state)
    // caps at its CURRENT quantity. IsAtCap's >= therefore disables the + stepper at
    // the current quantity for over-stock lines, while the line stays editable
    // (downward) and removable: the displayed quantity is never clamped down. A
    // stale-high snapshot — the one staleness this formula cannot see — is corrected at
    // the refused add (RefreshStockSnapshotOnRefusal); the server sale validation stays
    // authoritative for anything still rejected.
    public decimal GetStockCap(CartItem item) =>
        item.UnitType == "Weight"
            ? Math.Max(0m, Math.Max(item.Weight ?? 0m, item.Stock))
            : Math.Min(
                Math.Max(item.Quantity, (int)Math.Floor(Math.Clamp(item.Stock, 0m, int.MaxValue))),
                int.MaxValue);

    // Saturating product: a crafted near-MaxValue UnitPrice must not throw when
    // multiplied by the line quantity (bug-issue-48 class).
    private static decimal CalculateLineTotal(decimal unitPrice, decimal quantity)
        => RoundMoney(SaturatingMath.Multiply(unitPrice, quantity));

    protected override async Task PersistAsync()
    {
        await Storage.SetItemAsync(StorageKey, JsonSerializer.Serialize(Items));
    }
}
