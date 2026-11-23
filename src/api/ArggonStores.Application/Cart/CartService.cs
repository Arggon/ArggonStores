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




    private const int WeightQuantityMaxDecimalPlaces = CartItem.MaxWeightDecimalPlaces;







    public const int MaxLinesPerUpsert = 100;

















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










    private async Task<Dictionary<Guid, string>> GetUnitTypesByProductIdAsync(EcommerceCart cart, CancellationToken cancellationToken)
    {
        var productIds = cart.Items.Select(i => i.ProductId).Distinct().ToList();
        var unitTypes = await _productRepository.GetUnitTypesByProductIdsAsync(cart.StoreId, productIds, cancellationToken);

        return unitTypes.ToDictionary(
            p => p.ProductId,
            p => MapUnitType(p.UnitType));
    }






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
