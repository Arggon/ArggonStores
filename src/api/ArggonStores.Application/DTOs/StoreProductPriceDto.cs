namespace ArggonStores.Application.DTOs;

public class StoreProductPriceDto
{
    public Guid Id { get; set; }
    public Guid StoreId { get; set; }
    public Guid ProductId { get; set; }
    public decimal Price { get; set; }
    public DateTime UpdatedAt { get; set; }
}
