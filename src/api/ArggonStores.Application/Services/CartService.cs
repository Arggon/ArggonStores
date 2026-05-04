using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class CartService
{
    private readonly PosDbContext _context;
    private readonly IStoreProductPriceResolver _priceResolver;

    private sealed record ProductAvailability(
        Guid ProductId,
        string Name,
        string Barcode,
        decimal Price,
        decimal TaxRate,
        decimal AvailableStock);

    public CartService(PosDbContext context, IStoreProductPriceResolver priceResolver)
    {
        _context = context;
        _priceResolver = priceResolver;
    }

    public async Task<EcommerceCartDto?> GetCartByIdAsync(Guid id)
    {
        var cart = await _context.EcommerceCarts
            .AsNoTracking()
            .Include(c => c.Items)
            .SingleOrDefaultAsync(c => c.Id == id);

        return cart is null ? null : MapCart(cart);
    }

    public async Task<UpsertCartResult> UpsertCartAsync(CreateOrUpdateCartRequest request, Guid? storeId = null)
    {
        if (request.Items.Count == 0)
        {
            throw new InvalidOperationException("At least one item is required.");
        }

        var now = DateTime.UtcNow;
        EcommerceCart? cart;
        bool created;

        if (request.CartId.HasValue)
        {
            cart = await _context.EcommerceCarts
                .Include(c => c.Items)
                .SingleOrDefaultAsync(c => c.Id == request.CartId.Value);

            if (cart is null)
            {
                return UpsertCartResult.NotFound();
            }

            if (storeId.HasValue && cart.StoreId.HasValue && cart.StoreId != storeId.Value)
            {
                throw new InvalidOperationException("Cart does not belong to the specified store.");
            }

            _context.EcommerceCartItems.RemoveRange(cart.Items);
            cart.Items.Clear();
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

            await _context.EcommerceCarts.AddAsync(cart);
            created = true;
        }

        var effectiveStoreId = storeId ?? cart.StoreId;
        if (effectiveStoreId.HasValue && !cart.StoreId.HasValue)
        {
            cart.StoreId = effectiveStoreId;
        }

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await GetProductAvailabilityAsync(productIds, effectiveStoreId);

        if (products.Count != productIds.Count)
        {
            throw new InvalidOperationException("One or more products are unavailable.");
        }

        var cartItems = new List<EcommerceCartItem>();
        decimal subtotal = 0m;
        decimal taxTotal = 0m;

        foreach (var requestItem in request.Items)
        {
            if (requestItem.Quantity <= 0)
            {
                throw new InvalidOperationException("Quantity must be greater than zero.");
            }

            if (!products.TryGetValue(requestItem.ProductId, out var product))
            {
                throw new InvalidOperationException("One or more products are unavailable.");
            }

            if (product.AvailableStock < requestItem.Quantity)
            {
                throw new InvalidOperationException($"Insufficient stock for {product.Name}.");
            }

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
        cart.Items = cartItems;

        await _context.SaveChangesAsync();

        return new UpsertCartResult(MapCart(cart), created, true);
    }

    private async Task<Dictionary<Guid, ProductAvailability>> GetProductAvailabilityAsync(
        IReadOnlyCollection<Guid> productIds,
        Guid? storeId)
    {
        var query = _context.StoreInventories
            .AsNoTracking()
            .Where(si => productIds.Contains(si.ProductId));

        if (storeId.HasValue)
        {
            query = query.Where(si => si.StoreId == storeId.Value);
        }

        var availabilities = await query
            .Join(
                _context.Products.AsNoTracking(),
                inventory => inventory.ProductId,
                product => product.Id,
                (inventory, product) => new { inventory, product })
            .GroupBy(x => x.inventory.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                Name = g.First().product.Name,
                Barcode = g.First().product.Barcode,
                BasePrice = g.First().product.Price,
                TaxRate = g.First().product.TaxRate,
                AvailableStock = g.Sum(x => x.inventory.Stock)
            })
            .ToListAsync();

        var resolvedPrices = storeId.HasValue
            ? await _priceResolver.GetPricesAsync(productIds, storeId.Value)
            : new Dictionary<Guid, decimal>();

        return availabilities.ToDictionary(
            a => a.ProductId,
            a => new ProductAvailability(
                a.ProductId,
                a.Name,
                a.Barcode,
                resolvedPrices.GetValueOrDefault(a.ProductId, a.BasePrice),
                a.TaxRate,
                a.AvailableStock));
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
