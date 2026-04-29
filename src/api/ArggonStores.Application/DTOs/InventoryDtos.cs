namespace ArggonStores.Application.DTOs;

public class UpdateInventoryDto
{
    public decimal Stock { get; set; }
    public int MinStock { get; set; } = 10;
}

public class InventoryDto
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public decimal Stock { get; set; }
    public int MinStock { get; set; }
    public DateTime UpdatedAt { get; set; }
}
