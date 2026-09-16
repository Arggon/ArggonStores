namespace ArggonStores.Shared.Cart;

/// <summary>
/// Metadata keys carried alongside cart sync errors (ProblemDetails extensions),
/// shared between the API mapping layer and the Blazor client parser.
/// </summary>
public static class CartSyncErrorMetadata
{
    public const string ProductId = "productId";
    public const string AvailableQuantity = "availableQuantity";
    public const string RequestedQuantity = "requestedQuantity";
    public const string MaxLines = "maxLines";
}
