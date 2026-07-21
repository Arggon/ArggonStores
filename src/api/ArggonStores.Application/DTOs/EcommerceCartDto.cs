using ArggonStores.Shared;

namespace ArggonStores.Application.DTOs;

public class EcommerceCartDto
{
    public Guid Id { get; set; }
    public string? CustomerEmail { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<EcommerceCartItemDto> Items { get; set; } = [];
}
