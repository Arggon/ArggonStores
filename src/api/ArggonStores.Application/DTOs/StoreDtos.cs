namespace ArggonStores.Application.DTOs;

public class SelectProductsRequest
{
    public List<Guid> ProductIds { get; set; } = new();
}
