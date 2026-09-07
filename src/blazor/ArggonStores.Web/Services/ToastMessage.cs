namespace ArggonStores.Web.Services;

/// <summary>Visual severity of a toast, mirroring the types of <c>Toast.razor</c>.</summary>
public enum ToastType
{
    Info,
    Success,
    Error
}

/// <summary>
/// A single toast notification (OpenSpec add-storefront-cart-add-feedback-and-
/// sync-status). Rendered by the toast host with <c>Toast.razor</c>, which
/// consumes <see cref="DurationMs"/> as its auto-dismiss parameter.
/// </summary>
/// <param name="Message">Buyer-facing text (e.g. "Producto agregado al carrito").</param>
/// <param name="Type">Visual severity.</param>
/// <param name="DurationMs">Time before the toast auto-dismisses.</param>
/// <param name="Sequence">Monotonic instance id assigned by <c>ToastService.Show</c>;
/// lets the host distinguish a closing stale instance from a freshly shown one.</param>
public sealed record ToastMessage(string Message, ToastType Type, int DurationMs, long Sequence);
