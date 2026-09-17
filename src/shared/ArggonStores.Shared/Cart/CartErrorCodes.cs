namespace ArggonStores.Shared.Cart;

/// <summary>
/// Stable error codes and ProblemDetails extension metadata keys for cart rejections,
/// shared between the API mapping layer and the Blazor client parser.
/// </summary>
public static class CartErrorCodes
{
    /// <summary>ProblemDetails extension key carrying the machine-readable error code.</summary>
    public const string CodeKey = "code";

    public const string InsufficientStock = "insufficient-stock";

    /// <summary>Upsert rejected because the request exceeds the per-cart line cap (issue #47).</summary>
    public const string TooManyLines = "too-many-lines";

    /// <summary>Upsert rejected because a single line's Quantity exceeds the per-line cap (issue #46).</summary>
    public const string QuantityTooLarge = "quantity-too-large";
}
