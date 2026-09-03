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
    private string _subdomain = string.Empty;
    private Guid? _currentCartId;
    private const string StorageKeyPrefix = "storefront_cart_";

    // Idempotency marker (design D4, OpenSpec 227): subdomain whose storage this instance
    // has already loaded. Null until an initialization completes a storage read for a
    // concrete (non-empty) key; a swallowed read failure leaves it untouched so a later
    // call can retry. Compared against _subdomain, so SetSubdomain to a different
    // storefront invalidates prior initialization without any change to SetSubdomain.
    private string? _initializedForSubdomain;

    /// <summary>Server-side cart identifier, if one has been synced.</summary>
    public Guid? CurrentCartId => _currentCartId;

    /// <summary>Clears the server cart identity after a successful order or reset.</summary>
    // Not gated: a bare reference write with no awaits, only ever called externally (void
    // signature — the mutation gate is async-only and non-reentrant, so blocking on it here
    // could deadlock the UI thread). Gated sequences clear _currentCartId inline through
    // SyncCartWithServerCoreAsync instead.
    public void ClearServerCartId() => _currentCartId = null;

    public StorefrontCartState(IJSRuntime jsRuntime, IStorefrontService storefrontService, ILogger<StorefrontCartState> logger)
        : base(jsRuntime, logger)
    {
        _storefrontService = storefrontService;
        _logger = logger;
    }

    public void SetSubdomain(string subdomain) => _subdomain = subdomain;

    private string StorageKey => $"{StorageKeyPrefix}{_subdomain}";

    // Idempotent per storage key (design D4, OpenSpec 227): the storefront page
    // (Storefront.razor.cs) and the catalog (StorefrontCatalog.razor.cs) both run
    // SetSubdomain + InitializeAsync on the same scoped instance, so a re-invocation for
    // the active key is a no-op instead of re-appending the stored lines (spec: "Two
    // components initialize the same cart instance"). A subdomain change invalidates the
    // marker and forces a fresh load, which replaces in-memory contents so lines of the
    // previous storefront never survive (kept inside the shared mutation gate).
    public override async Task InitializeAsync()
    {
        // Flush-before-read (design D3): a pending debounced write must land before we
        // read storage back, or the load could observe a stale snapshot.
        await FlushPendingPersistAsync();

        await RunGatedAsync(async () =>
        {
            if (_initializedForSubdomain == _subdomain)
                return;

            var replacedItems = MutableItems.Count > 0;
            MutableItems.Clear();

            var notified = false;
            try
            {
                var stored = await LocalStorage.GetItemAsStringAsync(JsRuntime, StorageKey);
                if (!string.IsNullOrEmpty(stored))
                {
                    var data = JsonSerializer.Deserialize<StorefrontCartData>(stored);
                    if (data != null)
                    {
                        foreach (var item in data.Items)
                        {
                            if (!Guid.TryParse(item.ProductId, out var productGuid))
                                continue;

                            MutableItems.Add(new CartItem
                            {
                                ProductId = productGuid,
                                ProductName = item.ProductName ?? string.Empty,
                                Barcode = item.Barcode,
                                UnitType = item.UnitType ?? CartItem.UnitTypeUnit,
                                UnitPrice = item.UnitPrice ?? 0,
                                TaxRate = item.TaxRate ?? 0,
                                Quantity = (int)item.Quantity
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
                    _initializedForSubdomain = _subdomain;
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

    public async Task AddItem(StorefrontProductDto product)
    {
        await RunGatedAsync(async () =>
        {
            if (!product.InStock)
                return;

            var step = product.UnitType == "Weight" ? 0.5m : 1m;
            var existingIndex = MutableItems.FindIndex(i => i.ProductId == product.Id);

            if (existingIndex >= 0)
            {
                var existing = MutableItems[existingIndex];
                existing.Quantity = (int)(existing.Quantity + step);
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
                    Quantity = (int)step,
                    Stock = product.AvailableStock
                });
            }

            SchedulePersist();
            await SyncCartWithServerCoreAsync();
            NotifyStateChanged();
        });
    }

    public async Task RemoveItem(Guid productId)
        => await RunGatedAsync(() => RemoveItemCoreAsync(productId));

    // Shared mutation core; must only run while holding the mutation gate (from RunGatedAsync).
    private async Task RemoveItemCoreAsync(Guid productId)
    {
        var existingIndex = MutableItems.FindIndex(i => i.ProductId == productId);
        if (existingIndex >= 0)
        {
            MutableItems.RemoveAt(existingIndex);
            SchedulePersist();
            await SyncCartWithServerCoreAsync();
            NotifyStateChanged();
        }
    }

    // Quantities are intentionally NOT clamped client-side in the storefront. The
    // authoritative overselling gates are server-side: CartService upsert validation
    // (SyncCartWithServer) and SaleService fulfillment enforcement at checkout.
    public async Task UpdateQuantity(Guid productId, decimal quantity)
        => await RunGatedAsync(() => UpdateQuantityCoreAsync(productId, quantity));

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
            item.Quantity = (int)quantity;
            SchedulePersist();
            await SyncCartWithServerCoreAsync();
            NotifyStateChanged();
        }
    }

    public async Task ClearCart()
    {
        await RunGatedAsync(async () =>
        {
            MutableItems.Clear();
            SchedulePersist();
            await SyncCartWithServerCoreAsync();
            NotifyStateChanged();
        });
    }

    public decimal GetSubTotal() =>
        RoundMoney(MutableItems.Sum(i => i.UnitPrice * i.Quantity));

    public decimal GetTaxTotal() =>
        RoundMoney(MutableItems.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate));

    public decimal GetTotal() => RoundMoney(GetSubTotal() + GetTaxTotal());

    public async Task SyncCartWithServer()
        => await RunGatedAsync(SyncCartWithServerCoreAsync);

    // Shared mutation core; must only run while holding the mutation gate (from RunGatedAsync).
    // The public SyncCartWithServer is itself gated, and internal callers (AddItem, RemoveItem,
    // UpdateQuantity, ClearCart) already hold the gate — they must use this core, not the public
    // entry, or the non-reentrant gate would deadlock. The 404 retry recurses through the core;
    // 409 version conflicts resolve through one bounded refresh → re-apply → retry round (D3).
    private async Task SyncCartWithServerCoreAsync()
    {
        SchedulePersist();

        if (MutableItems.Count == 0)
        {
            if (!_currentCartId.HasValue)
                return;

            try
            {
                await _storefrontService.DeleteCartAsync(_currentCartId.Value, _subdomain);
                _currentCartId = null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error clearing cart on the server");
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
            await SyncCartWithServerCoreAsync();
            return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error syncing cart with the server");
        }
    }

    // One upsert of the current local items; runs under the gate. Updates the server cart
    // identity from the response and re-persists so the stored snapshot is the last write.
    private async Task UpsertLocalItemsAsync()
    {
        var cart = await _storefrontService.CreateOrUpdateCartAsync(BuildUpsertRequest(), _subdomain);
        _currentCartId = cart.Id;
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

    // Design D3 conflict resolution; must only run while holding the mutation gate. Bounded
    // to exactly one retry: refresh the server's authoritative cart, re-apply the visitor's
    // pending local lines on top (MergeServerCartWithLocalItems), retry the upsert once.
    // A second conflict adopts the server's current state and identity (spec: "Conflict
    // persists after retry"); a 404 during the retry re-enters the ordinary re-create path.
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

        // The merged list becomes both the displayed cart and the retried payload, so the
        // visitor always sees exactly what was sent to the server.
        ReplaceItems(MergeServerCartWithLocalItems(MapServerCartItems(refreshed), MutableItems));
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
            SchedulePersist();
        }
        catch (ApiException ex) when (ex.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
        {
            // Cart deleted elsewhere between refresh and retry: reuse the ordinary
            // re-create path (identity cleared, core re-run once — no conflict loop here,
            // the recursive core cannot 409 again with a null identity).
            _currentCartId = null;
            await SyncCartWithServerCoreAsync();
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
            var result = await _storefrontService.GetCartAsync(_currentCartId.Value);
            return result.Data;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error refreshing server cart {CartId}", _currentCartId);
            return null;
        }
    }

    // Maps server cart lines into local cart items. The server DTO carries no unit type
    // (a POS-side display concern), so server-originated lines default to Unit; quantity
    // truncates to int like every other storefront line in this class.
    private static List<CartItem> MapServerCartItems(PublicCartDto cart) =>
        cart.Items.Select(i => new CartItem
        {
            ProductId = i.ProductId,
            ProductName = i.ProductName,
            Barcode = i.Barcode,
            UnitPrice = i.UnitPrice,
            TaxRate = i.TaxRate,
            UnitType = CartItem.UnitTypeUnit,
            Quantity = (int)i.Quantity
        }).ToList();

    // Pure merge used to re-apply the visitor's pending change on top of the refreshed
    // server cart (design D3). Server lines are authoritative and kept as-is (server-only
    // lines survive); each local line is applied ADDITIVELY on the same product's server
    // line (server quantity + local quantity) or appended when the server lacks that
    // product. Keyed by ProductId, so the result can never contain duplicate product lines.
    // Documented trade-off (flagged for review): the upsert protocol carries whole lists,
    // not per-operation deltas, so a local line that merely mirrors the pre-conflict server
    // state adds again on merge — for non-additive mutations (UpdateQuantity / RemoveItem)
    // racing a concurrent writer this can over-count or resurrect a line. The additive
    // reading is the conservative anti-lost-update choice for the canonical "both sides
    // changed the cart" race, and if the retry conflicts again the server list is adopted
    // wholesale, bounding the effect to a single round.
    private static List<CartItem> MergeServerCartWithLocalItems(
        IReadOnlyList<CartItem> serverItems,
        IReadOnlyList<CartItem> localItems)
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
            if (indexByProduct.TryGetValue(localItem.ProductId, out var serverLine))
            {
                serverLine.Quantity = (int)(serverLine.Quantity + localItem.Quantity);
            }
            else
            {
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
            await LocalStorage.RemoveItemAsync(JsRuntime, StorageKey);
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
                Quantity = i.Quantity
            }).ToList()
        };

        await LocalStorage.SetItemAsync(JsRuntime, StorageKey, JsonSerializer.Serialize(data));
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
    }
}
