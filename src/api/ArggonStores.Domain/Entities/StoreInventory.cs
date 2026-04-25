namespace ArggonStores.Domain.Entities;

public class StoreInventory
{
    public Guid Id { get; set; }
    public Guid StoreId { get; set; }
    public Guid ProductId { get; set; }
    public int Stock { get; set; }
    public int MinStock { get; set; } = 10;
    public DateTime UpdatedAt { get; set; }

    public Store? Store { get; set; }
    public Product? Product { get; set; }
}