using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

public class StoreInventory : ITenantScoped
{
    public StoreInventory()
    {
    }

    internal StoreInventory(decimal stock)
    {
        Stock = stock;
    }

    public StoreInventory(Guid id, Guid storeId, Guid productId, decimal stock, int minStock, DateTime updatedAt)
    {
        Id = id;
        StoreId = storeId;
        ProductId = productId;
        Stock = stock;
        MinStock = minStock;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid ProductId { get; private set; }
    public decimal Stock { get; private set; }
    public int MinStock { get; private set; } = 10;
    public DateTime UpdatedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    public void DeductStock(decimal quantity)
    {
        if (quantity <= 0)
        {
            throw new DomainValidationException("Quantity must be greater than zero.");
        }

        if (quantity > Stock)
        {
            throw new InsufficientStockException("Insufficient stock.");
        }

        Stock -= quantity;
        UpdatedAt = DateTime.UtcNow;
    }

    public void RestoreStock(decimal quantity)
    {
        if (quantity <= 0)
        {
            throw new DomainValidationException("Quantity must be greater than zero.");
        }

        Stock += quantity;
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetStock(decimal stock, int minStock)
    {
        if (stock < 0)
        {
            throw new DomainValidationException("Stock cannot be negative.");
        }

        if (minStock < 0)
        {
            throw new DomainValidationException("Min stock cannot be negative.");
        }

        Stock = stock;
        MinStock = minStock;
        UpdatedAt = DateTime.UtcNow;
    }
}
