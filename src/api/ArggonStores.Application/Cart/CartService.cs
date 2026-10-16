using ArggonStores.Application.Cart;
using ArggonStores.Application.Common;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;
using ArggonStores.Domain;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Cart;

public class CartService : ICartService
{
    // Accepts any quantity on the shared weight grid (CartItem.MaxWeightDecimalPlaces,
    // up to 2 decimals — the same rule stock reception applies); the client steppers snap
    // typed entry onto the same grid, so the client cannot produce a quantity the server
    // rejects (task-align-weight-quantities-to-two-decimals).
    private const int WeightQuantityMaxDecimalPlaces = CartItem.MaxWeightDecimalPlaces;

    /// <summary>
    /// Upper bound on the number of lines accepted per upsert request (issue #47).
    /// Real storefront carts are far smaller; the cap prevents unbounded per-request
    /// work (payload size + one availability lookup per distinct product). Checked
    /// before any DB access so oversized payloads are rejected cheaply.
    /// </summary>
    public const int MaxLinesPerUpsert = 100;

    /// <summary>
    /// Upper bound on the requested Quantity of a single cart line (issue #46).
    /// Until now only available stock limited Quantity, so a misconfigured stock
    /// (e.g. 999999999999.99) would accept absurd amounts. One cap for both unit
    /// and weight products: 10 000 units already dwarfs any legit grocery basket,
    /// and weight lines are further bounded to 2 decimal places (a 5-digit integer
    /// part of kg is not a plausible storefront order) and to the shared 2-decimal
    /// weight grid (<see cref="CartItem.MaxWeightDecimalPlaces"/>). Checked in the per-line
    /// validation stage, before the stock comparison, so an over-cap line reports
    /// the cap — not stock — as the reason.
    /// <para>
    /// The value lives in <see cref="CartLimits"/> (ArggonStores.Shared) so the
    /// storefront cart's hydration clamp (bug-crafted-cart-hydration-cap) enforces
    /// the exact bound the server enforces — one source of truth, no drift.
    /// </para>
    /// </summary>
    public const decimal MaxQuantityPerLine = CartLimits.MaxQuantityPerLine;

    private readonly ICartRepository _cartRepository;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IProductRepository _productRepository;
    private readonly IStoreProductPriceRepository _storeProductPriceRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICartUpsertBarrier _upsertBarrier;
    private readonly ITaxPolicy _taxPolicy;
    private readonly ILogger<CartService> _logger;

    private sealed record ProductAvailability(
        Guid ProductId,
        string Name,
        string Barcode,
        decimal Price,
        decimal TaxRate,
        decimal AvailableStock,
        Domain.Enums.UnitType UnitType);

    public CartService(
        ICartRepository cartRepository,
        IStoreInventoryRepository storeInventoryRepository,
        IProductRepository productRepository,
        IStoreProductPriceRepository storeProductPriceRepository,
        IUnitOfWork unitOfWork,
        ICartUpsertBarrier upsertBarrier,
        ITaxPolicy taxPolicy,
        ILogger<CartService> logger)
    {
        _cartRepository = cartRepository;
        _storeInventoryRepository = storeInventoryRepository;
        _productRepository = productRepository;
        _storeProductPriceRepository = storeProductPriceRepository;
        _unitOfWork = unitOfWork;
        _upsertBarrier = upsertBarrier;
        _taxPolicy = taxPolicy;
        _logger = logger;
    }

    public async Task<EcommerceCartDto?> GetCartByIdAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default)
    {
        var cart = await _cartRepository.GetWithItemsAsync(id, cancellationToken);

        if (cart is null || cart.StoreId != storeId)
            return null;

        return MapCart(cart, !_taxPolicy.TaxesEnabled, await GetUnitTypesByProductIdAsync(cart, cancellationToken));
    }

    public async Task<bool> DeleteCartAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default)
    {
        var cart = await _cartRepository.GetByIdAsync(id, cancellationToken);

        if (cart is null || cart.StoreId != storeId)
            return false;

        _cartRepository.Remove(cart);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<ErrorOr<UpsertCartResult>> UpsertCartAsync(CreateOrUpdateCartRequest request, Guid storeId, CancellationToken cancellationToken = default)
    {
        if (request.Items.Count == 0)
            return Error.Validation(description: "At least one item is required.");

        // Checked against the raw request (not the purchasable-filtered list) and
        // before any repository call: an oversized payload must not pay for lookups.
        if (request.Items.Count > MaxLinesPerUpsert)
            return Error.Validation(
                code: CartErrorCodes.TooManyLines,
                description: $"The cart cannot contain more than {MaxLinesPerUpsert} lines.",
                metadata: new Dictionary<string, object>
                {
                    [CartSyncErrorMetadata.MaxLines] = MaxLinesPerUpsert
                });

        var now = DateTime.UtcNow;
        EcommerceCart cart;
        bool created;

        if (request.CartId.HasValue)
        {
            var existingCart = await _cartRepository.GetWithItemsTrackingAsync(request.CartId.Value, cancellationToken);

            if (existingCart is null || existingCart.StoreId != storeId)
                return Error.NotFound(description: "Cart not found.");

            cart = existingCart;
            created = false;
        }
        else
        {
            cart = new EcommerceCart(Guid.NewGuid(), storeId, now);

            await _cartRepository.AddAsync(cart, cancellationToken);
            created = true;
        }

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await GetProductAvailabilityAsync(productIds, storeId, cancellationToken);

        // Lines for products that are no longer purchasable in this store (inactive,
        // not stocked, or unpriced — the storefront never lists them) are dropped
        // instead of rejecting the whole upsert (bug-issue-58): the client re-sends
        // every persisted line on each sync, so one stale localStorage line must not
        // block persistence of the rest of the guest cart. If nothing valid remains,
        // the upsert is rejected as before.
        var purchasableItems = request.Items
            .Where(i => products.TryGetValue(i.ProductId, out var product) && product.Price > 0m)
            .ToList();

        if (purchasableItems.Count == 0)
            return Error.Validation(description: "One or more products are unavailable.");

        var unitTypesByProductId = products.ToDictionary(
            p => p.Key,
            p => MapUnitType(p.Value.UnitType));

        var cartItems = new List<EcommerceCartItem>();
        decimal subtotal = 0m;
        decimal taxTotal = 0m;

        foreach (var requestItem in purchasableItems)
        {
            if (requestItem.Quantity <= 0)
                return Error.Validation(description: "Quantity must be greater than zero.");

            // issue #46: reject absurd quantities before the stock comparison so an
            // over-cap line is reported as a cap violation, not as insufficient stock.
            if (requestItem.Quantity > MaxQuantityPerLine)
                return Error.Validation(
                    code: CartErrorCodes.QuantityTooLarge,
                    description: $"Quantity for a single line cannot exceed {MaxQuantityPerLine}.",
                    metadata: new Dictionary<string, object>
                    {
                        [CartSyncErrorMetadata.ProductId] = requestItem.ProductId,
                        [CartSyncErrorMetadata.RequestedQuantity] = requestItem.Quantity,
                        [CartSyncErrorMetadata.MaxQuantity] = MaxQuantityPerLine
                    });

            if (!products.TryGetValue(requestItem.ProductId, out var product))
                return Error.Validation(description: "One or more products are unavailable.");

            if (product.AvailableStock < requestItem.Quantity)
                return Error.Validation(
                    code: CartErrorCodes.InsufficientStock,
                    description: $"Insufficient stock for {product.Name}.",
                    metadata: new Dictionary<string, object>
                    {
                        [CartSyncErrorMetadata.ProductId] = product.ProductId,

                        // task-issue-32: report the ADJUST-TO value min(available, requested),
                        // never a raw live-stock readout — the client only needs the quantity
                        // the rejected line can be set to (its "adjust to N" action), and the
                        // anonymous endpoint must not publish exact stock beyond what the
                        // caller's own request implies. The rejection fires only when
                        // available < requested, so the reported value always equals the
                        // quantity the line can be adjusted to; the same min applies to
                        // weight products (e.g. requested 2.5 kg vs 1.3 kg in stock → 1.3).
                        [CartSyncErrorMetadata.AvailableQuantity] = Math.Min(product.AvailableStock, requestItem.Quantity),
                        [CartSyncErrorMetadata.RequestedQuantity] = requestItem.Quantity
                    });

            var unitType = MapUnitType(product.UnitType);

            if (unitType == CartItem.UnitTypeUnit &&
                (requestItem.Quantity < 1 || requestItem.Quantity != Math.Floor(requestItem.Quantity)))
                return Error.Validation(description: $"Invalid quantity for {product.Name}: whole units only.");

            if (unitType == CartItem.UnitTypeWeight &&
                decimal.Round(requestItem.Quantity, WeightQuantityMaxDecimalPlaces, MidpointRounding.ToEven) != requestItem.Quantity)
                return Error.Validation(description: $"Invalid quantity for {product.Name}: at most {WeightQuantityMaxDecimalPlaces} decimal places for weight products.");

            // Tax kill-switch (task-flag-disable-taxes): with Features:Taxes:Enabled
            // off the effective rate is 0, so the line tax totals zero AND the line
            // snapshot stamps 0 — orders copy cart items verbatim and the order→sale
            // conversion copies order snapshots, so a consistent 0 keeps the whole
            // cart→order→sale chain tax-free without touching OrderService.
            var effectiveTaxRate = _taxPolicy.TaxesEnabled ? product.TaxRate : 0m;

            var lineSubtotal = Money.Round(product.Price * requestItem.Quantity);
            var lineTaxTotal = Money.Round(lineSubtotal * effectiveTaxRate);
            var lineTotal = Money.Round(lineSubtotal + lineTaxTotal);

            subtotal += lineSubtotal;
            taxTotal += lineTaxTotal;

            cartItems.Add(new EcommerceCartItem(
                Guid.NewGuid(),
                product.ProductId,
                product.Name,
                product.Barcode,
                product.Price,
                requestItem.Quantity,
                effectiveTaxRate,
                lineSubtotal,
                lineTaxTotal,
                lineTotal));
        }

        // Stage the replacement only after all validation passed: the cart still
        // holds its previous items here (the collection is replaced below), so a
        // failed upsert never stages or persists any mutation.
        if (!created)
            _cartRepository.RemoveItems(cart.Items);

        var customerEmail = string.IsNullOrWhiteSpace(request.CustomerEmail) ? null : request.CustomerEmail.Trim();
        var total = Money.Round(subtotal + taxTotal);

        foreach (var item in cartItems)
            item.Cart = cart;

        cart.Items = cartItems;

        if (!created)
            await _cartRepository.AddItemsAsync(cartItems, cancellationToken);

        if (created)
        {
            cart.SetTotals(
                Money.Round(subtotal),
                Money.Round(taxTotal),
                total,
                customerEmail,
                now);

            // Optional test seam: when armed, blocks until all concurrent upserts of
            // this cart have read their (now-stale) concurrency token before any
            // commits, making the optimistic-concurrency race deterministic. No-op in prod.
            await _upsertBarrier.WaitAsync(cancellationToken);

            try
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(ex, "Concurrency conflict while saving cart {CartId} for store {StoreId}", cart.Id, storeId);
                return Error.Conflict(description: "The cart was modified by another operation. Please try again.");
            }

            return new UpsertCartResult(MapCart(cart, !_taxPolicy.TaxesEnabled, unitTypesByProductId), created, true);
        }

        // The barrier runs BEFORE the guarded write: a retry by the Npgsql
        // execution strategy must never re-await it (would deadlock the test).
        await _upsertBarrier.WaitAsync(cancellationToken);

        var conflict = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (!await _cartRepository.TryUpdateWithVersionAsync(
                    cart.Id,
                    cart.Version,
                    Money.Round(subtotal),
                    Money.Round(taxTotal),
                    total,
                    customerEmail,
                    now,
                    ct))
            {
                return true;
            }

            await _unitOfWork.SaveChangesAsync(ct);
            return false;
        }, cancellationToken);

        if (conflict)
        {
            _logger.LogWarning("Concurrency conflict while saving cart {CartId} for store {StoreId}", cart.Id, storeId);
            return Error.Conflict(description: "The cart was modified by another operation. Please try again.");
        }

        cart.SetTotals(
            Money.Round(subtotal),
            Money.Round(taxTotal),
            total,
            customerEmail,
            now);

        return new UpsertCartResult(MapCart(cart, !_taxPolicy.TaxesEnabled, unitTypesByProductId), created, true);
    }

    /// <summary>
    /// Resolves the unit types for a cart's lines on the read path, scoped to
    /// the cart's store (issue #51): the lookup mirrors the upsert path's
    /// store-scoped availability semantics, so a product that is inactive or
    /// delisted from this store (including a product deleted after the line was
    /// written) contributes no entry. <see cref="MapCart"/> then falls back to
    /// <see cref="CartItem.UnitTypeUnit"/> for such lines — a documented,
    /// display-only default, never a re-validation of the line.
    /// </summary>
    private async Task<Dictionary<Guid, string>> GetUnitTypesByProductIdAsync(EcommerceCart cart, CancellationToken cancellationToken)
    {
        var productIds = cart.Items.Select(i => i.ProductId).Distinct().ToList();
        var unitTypes = await _productRepository.GetUnitTypesByProductIdsAsync(cart.StoreId, productIds, cancellationToken);

        return unitTypes.ToDictionary(
            p => p.ProductId,
            p => MapUnitType(p.UnitType));
    }

    /// <summary>
    /// Maps the domain enum to the shared wire constant. Mirrors
    /// <see cref="Domain.Enums.UnitType"/> onto <see cref="CartItem"/> unit type strings;
    /// update both together if a new unit type is added.
    /// </summary>
    private static string MapUnitType(Domain.Enums.UnitType unitType) =>
        unitType == Domain.Enums.UnitType.Weight ? CartItem.UnitTypeWeight : CartItem.UnitTypeUnit;

    private async Task<Dictionary<Guid, ProductAvailability>> GetProductAvailabilityAsync(
        IReadOnlyCollection<Guid> productIds,
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var productIdList = productIds.ToList();

        var inventory = await _storeInventoryRepository.GetByStoreProductIdsAsync(storeId, productIdList, cancellationToken);
        var products = await _productRepository.GetByIdsAsync(productIdList, cancellationToken);
        var storePrices = await _storeProductPriceRepository.GetPricesForProductsAsync(storeId, productIdList, cancellationToken);
        var priceDict = storePrices.ToDictionary(sp => sp.ProductId, sp => sp.Price);
        var productDict = products.ToDictionary(p => p.Id);

        return inventory
            .GroupBy(i => i.ProductId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var p = productDict.GetValueOrDefault(g.Key);
                    return new ProductAvailability(
                        g.Key,
                        p?.Name ?? "",
                        p?.Barcode ?? "",
                        priceDict.GetValueOrDefault(g.Key),
                        p?.TaxRate ?? 0m,
                        g.Sum(i => i.Stock),
                        p?.UnitType ?? Domain.Enums.UnitType.Unit);
                });
    }

    private static EcommerceCartDto MapCart(EcommerceCart cart, bool taxesOff, IReadOnlyDictionary<Guid, string> unitTypesByProductId)
    {
        // Tax kill-switch (bug-taxes-flag-stale-cart-order): a cart persisted while
        // taxes were on keeps its IVA snapshot until it is rewritten; with taxes off
        // it is presented tax-free so the shopper never sees a tax the order won't charge.
        return new EcommerceCartDto
        {
            Id = cart.Id,
            CustomerEmail = cart.CustomerEmail,
            SubTotal = cart.SubTotal,
            TaxTotal = taxesOff ? 0m : cart.TaxTotal,
            Total = taxesOff ? cart.SubTotal : cart.Total,
            CreatedAt = cart.CreatedAt,
            UpdatedAt = cart.UpdatedAt,
            Items = cart.Items
                .OrderBy(i => i.ProductName)
                .Select(i => new EcommerceCartItemDto
                {
                    ProductId = i.ProductId,
                    ProductName = i.ProductName,
                    Barcode = i.Barcode,
                    UnitPrice = i.UnitPrice,
                    Quantity = i.Quantity,
                    UnitType = unitTypesByProductId.GetValueOrDefault(i.ProductId, CartItem.UnitTypeUnit),
                    TaxRate = taxesOff ? 0m : i.TaxRate,
                    LineSubTotal = i.LineSubTotal,
                    LineTaxTotal = taxesOff ? 0m : i.LineTaxTotal,
                    LineTotal = taxesOff ? i.LineSubTotal : i.LineTotal
                })
                .ToList()
        };
    }
}

public sealed record UpsertCartResult(EcommerceCartDto? Cart, bool Created, bool Found);
