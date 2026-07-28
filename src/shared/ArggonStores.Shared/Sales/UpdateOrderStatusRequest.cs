namespace ArggonStores.Shared.Sales;

/// <summary>Request payload for updating the status of an existing order.</summary>
public record UpdateOrderStatusRequest
{
    /// <summary>New status value for the order (e.g. Confirmed, Shipped, Cancelled).</summary>
    public string Status { get; init; } = string.Empty;
}
