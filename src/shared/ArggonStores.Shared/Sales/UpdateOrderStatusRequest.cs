namespace ArggonStores.Shared.Sales;


public record UpdateOrderStatusRequest
{

    public string Status { get; init; } = string.Empty;
}
