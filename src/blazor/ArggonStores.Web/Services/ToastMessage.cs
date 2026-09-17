namespace ArggonStores.Web.Services;

/// <summary>Visual severity of a toast, mirroring the type semantics of <c>Toast.razor</c>. Single source of truth for toast typing (task-issue-14): unknown or misspelled severities no longer compile.</summary>
public enum ToastType
{
    Info,
    Success,
    /// <summary>Assertive semantics: rendered with role="alert".</summary>
    Error,
    /// <summary>Assertive semantics: rendered with role="alert".</summary>
    Warning
}

/// <summary>
/// A single toast notification (OpenSpec add-storefront-cart-add-feedback-and-
/// sync-status). Rendered by the toast host with <c>Toast.razor</c>, which
/// mounts it with auto-dismiss disabled (<c>Duration="0"</c>);
/// <c>ToastService</c> owns the auto-dismiss timing.
/// </summary>
/// <param name="Message">Buyer-facing text (e.g. "Producto agregado al carrito").</param>
/// <param name="Type">Visual severity.</param>
/// <param name="Sequence">Monotonic instance id assigned by <c>ToastService.Show</c>;
/// lets the host distinguish a closing stale instance from a freshly shown one.</param>
public sealed record ToastMessage(string Message, ToastType Type, long Sequence);
