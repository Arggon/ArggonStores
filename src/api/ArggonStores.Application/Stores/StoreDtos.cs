namespace ArggonStores.Application.Stores;

public class SelectProductsRequest
{
    public List<Guid> ProductIds { get; set; } = new();
}
