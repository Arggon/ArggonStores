namespace ArggonStores.Application.DTOs;

public class PriceHistoryDto
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Guid? StoreId { get; set; }
    public decimal Price { get; set; }
    public DateTime ChangedAt { get; set; }
    public string? ChangedByUserName { get; set; }
}
