namespace ArggonStores.Domain.Entities;

public class StoreProductPrice
{
    public Guid Id { get; set; }
    public Guid StoreId { get; set; }
    public Guid ProductId { get; set; }
    public decimal Price { get; set; }
    public DateTime UpdatedAt { get; set; }
}
