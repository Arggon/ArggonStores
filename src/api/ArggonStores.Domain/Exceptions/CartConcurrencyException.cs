namespace ArggonStores.Domain.Exceptions;

/// <summary>
/// Raised when order creation loses the cart row's optimistic-concurrency race
/// and the conflict survives the single re-read retry: a concurrent cart
/// upsert committed between the order path's cart read and its guarded cart
/// delete (the delete matched no rows — the cart's xmin, surfaced as
/// <c>EcommerceCart.Version</c>, moved under it). Expected operational
/// failure, not a fault: controllers map it to HTTP 409 Conflict with a
/// review-your-cart message so the shopper can re-check their cart and retry,
/// never a 500.
/// </summary>
public class CartConcurrencyException : Exception
{
    public CartConcurrencyException()
    {
    }

    public CartConcurrencyException(string message) : base(message)
    {
    }

    public CartConcurrencyException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
