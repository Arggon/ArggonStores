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

    public async Task<EcommerceCartDto?> GetCartByIdAsync(Guid id, Guid storeId)
    {
        var cart = await _context.EcommerceCarts
            .AsNoTracking()
            .Include(c => c.Items)
            .SingleOrDefaultAsync(c => c.Id == id && c.StoreId == storeId);

        return cart is null ? null : MapCart(cart);
    }

    public async Task<bool> DeleteCartAsync(Guid id, Guid storeId)
    {
        var cart = await _context.EcommerceCarts
            .SingleOrDefaultAsync(c => c.Id == id && c.StoreId == storeId);

        if (cart is null)
        {
            return false;
        }

        _context.EcommerceCarts.Remove(cart);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<UpsertCartResult> UpsertCartAsync(CreateOrUpdateCartRequest request, Guid storeId)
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
            var existingCart = await _context.EcommerceCarts
                .AsNoTracking()
                .SingleOrDefaultAsync(c => c.Id == request.CartId.Value && c.StoreId == storeId);

            if (existingCart is null)
            {
                return UpsertCartResult.NotFound();
            }

            await _context.Database.ExecuteSqlRawAsync(
                "DELETE FROM \"EcommerceCartItems\" WHERE \"EcommerceCartId\" = {0}",
                request.CartId.Value);

cart = new EcommerceCart
            {
                Id = request.CartId.Value,
                StoreId = storeId,
                CreatedAt = existingCart.CreatedAt
            };
            _context.EcommerceCarts.Update(cart);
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

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await GetProductAvailabilityAsync(productIds, storeId);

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
        
        if (created)
        {
            foreach (var item in cartItems)
            {
                item.Cart = cart;
            }
            cart.Items = cartItems;
        }
        else
        {
            foreach (var item in cartItems)
            {
                item.Cart = cart;
                _context.EcommerceCartItems.Add(item);
            }
        }

        await _context.SaveChangesAsync();

        return new UpsertCartResult(MapCart(cart), created, true);
    }

    private async Task<Dictionary<Guid, ProductAvailability>> GetProductAvailabilityAsync(
        IReadOnlyCollection<Guid> productIds,
        Guid storeId)
    {
        var query = _context.StoreInventories
            .AsNoTracking()
            .Where(si => productIds.Contains(si.ProductId) && si.StoreId == storeId);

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

        var resolvedPrices = await _priceResolver.GetPricesAsync(productIds, storeId);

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
