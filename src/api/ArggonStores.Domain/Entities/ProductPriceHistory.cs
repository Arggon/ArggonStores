namespace ArggonStores.Domain.Entities;

public class ProductPriceHistory
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Guid? StoreId { get; set; }
    public decimal Price { get; set; }
    public DateTime ChangedAt { get; set; }
    public Guid? ChangedByUserId { get; set; }
}
