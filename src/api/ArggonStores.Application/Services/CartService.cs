using ArggonStores.Application.Abstractions;
using ArggonStores.Shared;
using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Services;

public class CartService : ICartService
{
    private readonly ICartRepository _cartRepository;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IProductRepository _productRepository;
    private readonly IStoreProductPriceRepository _storeProductPriceRepository;
    private readonly IUnitOfWork _unitOfWork;

    private sealed record ProductAvailability(
        Guid ProductId,
        string Name,
        string Barcode,
        decimal Price,
        decimal TaxRate,
        decimal AvailableStock);

    public CartService(
        ICartRepository cartRepository,
        IStoreInventoryRepository storeInventoryRepository,
        IProductRepository productRepository,
        IStoreProductPriceRepository storeProductPriceRepository,
        IUnitOfWork unitOfWork)
    {
        _cartRepository = cartRepository;
        _storeInventoryRepository = storeInventoryRepository;
        _productRepository = productRepository;
        _storeProductPriceRepository = storeProductPriceRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<EcommerceCartDto?> GetCartByIdAsync(Guid id, Guid storeId)
    {
        var cart = await _cartRepository.GetWithItemsAsync(id);

        if (cart is null || cart.StoreId != storeId)
            return null;

        return MapCart(cart);
    }

    public async Task<bool> DeleteCartAsync(Guid id, Guid storeId)
    {
        var cart = await _cartRepository.GetByIdAsync(id);

        if (cart is null || cart.StoreId != storeId)
            return false;

        _cartRepository.Remove(cart);
        await _unitOfWork.SaveChangesAsync();
        return true;
    }

    public async Task<UpsertCartResult> UpsertCartAsync(CreateOrUpdateCartRequest request, Guid storeId)
    {
        if (request.Items.Count == 0)
            throw new InvalidOperationException("At least one item is required.");

        var now = DateTime.UtcNow;
        EcommerceCart cart;
        bool created;

        if (request.CartId.HasValue)
        {
            var existingCart = await _cartRepository.GetWithItemsAsync(request.CartId.Value);

            if (existingCart is null || existingCart.StoreId != storeId)
                return UpsertCartResult.NotFound();

            await _cartRepository.DeleteCartItemsRawAsync(request.CartId.Value);

            cart = new EcommerceCart
            {
                Id = request.CartId.Value,
                StoreId = storeId,
                CreatedAt = existingCart.CreatedAt
            };
            _cartRepository.Update(cart);
            created = false;
        }
        else
        {
            cart = new EcommerceCart
            {
                Id = Guid.NewGuid(),
                CreatedAt = now,
                StoreId = storeId
            };

            await _cartRepository.AddAsync(cart);
            created = true;
        }

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await GetProductAvailabilityAsync(productIds, storeId);

        if (products.Count != productIds.Count)
            throw new InvalidOperationException("One or more products are unavailable.");

        var cartItems = new List<EcommerceCartItem>();
        decimal subtotal = 0m;
        decimal taxTotal = 0m;

        foreach (var requestItem in request.Items)
        {
            if (requestItem.Quantity <= 0)
                throw new InvalidOperationException("Quantity must be greater than zero.");

            if (!products.TryGetValue(requestItem.ProductId, out var product))
                throw new InvalidOperationException("One or more products are unavailable.");

            if (product.AvailableStock < requestItem.Quantity)
                throw new InvalidOperationException($"Insufficient stock for {product.Name}.");

            var lineSubtotal = RoundMoney(product.Price * requestItem.Quantity);
            var lineTaxTotal = RoundMoney(lineSubtotal * product.TaxRate);
            var lineTotal = RoundMoney(lineSubtotal + lineTaxTotal);

            subtotal += lineSubtotal;
            taxTotal += lineTaxTotal;

            cartItems.Add(new EcommerceCartItem
            {
                Id = Guid.NewGuid(),
                Cart = cart,
                ProductId = product.ProductId,
                ProductName = product.Name,
                Barcode = product.Barcode,
                UnitPrice = product.Price,
                Quantity = requestItem.Quantity,
                TaxRate = product.TaxRate,
                LineSubTotal = lineSubtotal,
                LineTaxTotal = lineTaxTotal,
                LineTotal = lineTotal
            });
        }

        cart.CustomerEmail = string.IsNullOrWhiteSpace(request.CustomerEmail) ? null : request.CustomerEmail.Trim();
        cart.SubTotal = RoundMoney(subtotal);
        cart.TaxTotal = RoundMoney(taxTotal);
        cart.Total = RoundMoney(subtotal + taxTotal);
        cart.UpdatedAt = now;

        foreach (var item in cartItems)
            item.Cart = cart;

        cart.Items = cartItems;

        await _unitOfWork.SaveChangesAsync();

        return new UpsertCartResult(MapCart(cart), created, true);
    }

    private async Task<Dictionary<Guid, ProductAvailability>> GetProductAvailabilityAsync(
        IReadOnlyCollection<Guid> productIds,
        Guid storeId)
    {
        var productIdList = productIds.ToList();

        var inventory = await _storeInventoryRepository.GetByStoreProductIdsAsync(storeId, productIdList);
        var allProducts = await _productRepository.GetAllAsync();
        var storePrices = await _storeProductPriceRepository.GetPricesForProductsAsync(storeId, productIdList);
        var priceDict = storePrices.ToDictionary(sp => sp.ProductId, sp => sp.Price);
        var productDict = allProducts.Where(p => productIds.Contains(p.Id)).ToDictionary(p => p.Id);

        return inventory
            .GroupBy(i => i.ProductId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var p = productDict.GetValueOrDefault(g.Key);
                    var basePrice = p?.Price ?? 0m;
                    return new ProductAvailability(
                        g.Key,
                        p?.Name ?? "",
                        p?.Barcode ?? "",
                        priceDict.GetValueOrDefault(g.Key, basePrice),
                        p?.TaxRate ?? 0m,
                        g.Sum(i => i.Stock));
                });
    }

    private static EcommerceCartDto MapCart(EcommerceCart cart)
    {
        return new EcommerceCartDto
        {
            Id = cart.Id,
            CustomerEmail = cart.CustomerEmail,
            SubTotal = cart.SubTotal,
            TaxTotal = cart.TaxTotal,
            Total = cart.Total,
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
                    TaxRate = i.TaxRate,
                    LineSubTotal = i.LineSubTotal,
                    LineTaxTotal = i.LineTaxTotal,
                    LineTotal = i.LineTotal
                })
                .ToList()
        };
    }

    private static decimal RoundMoney(decimal value)
    {
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}

public sealed record UpsertCartResult(EcommerceCartDto? Cart, bool Created, bool Found)
{
    public static UpsertCartResult NotFound() => new(null, false, false);
}
