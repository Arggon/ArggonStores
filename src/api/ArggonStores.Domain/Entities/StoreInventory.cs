namespace ArggonStores.Domain.Entities;

public class StoreInventory
{
    public Guid Id { get; set; }
    public Guid StoreId { get; set; }
    public Guid ProductId { get; set; }
    public decimal Stock { get; set; }
    public int MinStock { get; set; } = 10;
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
