using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class CartService
{
    private readonly PosDbContext _context;

    public CartService(PosDbContext context)
    {
        _context = context;
    }

    public async Task<EcommerceCartDto?> GetCartByIdAsync(Guid id)
    {
        var cart = await _context.EcommerceCarts
            .AsNoTracking()
            .Include(c => c.Items)
            .SingleOrDefaultAsync(c => c.Id == id);

        return cart is null ? null : MapCart(cart);
    }

    public async Task<UpsertCartResult> UpsertCartAsync(CreateOrUpdateCartRequest request)
    {
        if (request.Items.Count == 0)
        {
            throw new InvalidOperationException("At least one item is required.");
        }

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _context.Products
            .Where(p => p.IsActive && productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);

        if (products.Count != productIds.Count)
        {
            throw new InvalidOperationException("One or more products are unavailable.");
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

            _context.EcommerceCartItems.RemoveRange(cart.Items);
            cart.Items.Clear();
            created = false;
        }
        else
        {
            cart = new EcommerceCart
            {
                Id = Guid.NewGuid(),
                CreatedAt = now
            };

            await _context.EcommerceCarts.AddAsync(cart);
            created = true;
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

            if (product.Stock < requestItem.Quantity)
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
                ProductId = product.Id,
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
