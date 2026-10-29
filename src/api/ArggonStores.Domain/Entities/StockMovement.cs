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

    /// <summary>Order that caused the movement, when there is one (#759).</summary>
    public Guid? EcommerceOrderId { get; set; }

    public StockMovementReason Reason { get; set; } = StockMovementReason.Unspecified;

    /// <summary>Name of the partial unique index that backstops a full-order double restore.</summary>
    public const string OrderStockRestoreUniqueIndexName = "IX_StockMovements_EcommerceOrderId_ProductId_Reason";

    public Product Product { get; set; } = null!;
    public User? User { get; set; }
}
