using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

public class StockMovement
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Guid? StoreId { get; set; }
    public decimal Quantity { get; set; }
    public MovementType Type { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? UserId { get; set; }
    public string? Notes { get; set; }

    public Product Product { get; set; } = null!;
    public User? User { get; set; }
}
