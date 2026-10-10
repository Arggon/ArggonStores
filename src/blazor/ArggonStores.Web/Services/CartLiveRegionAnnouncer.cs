namespace ArggonStores.Web.Services;

/// <summary>
/// Pure announcement logic for the StorefrontCartAside live region (OpenSpec
/// structured-error-codes-cart-stock-rejections, task 4.1). Diffing lives here so
/// it is unit-testable without a DOM. Messages are only produced for actual
/// transitions: errors are diffed by identity AND content (a replaced error with
/// an unchanged line count still announces assertively), and an unchanged count
/// with unchanged errors produces no "Cantidad actualizada" status (the prior
/// announcement content is still on screen, so re-announcing it is noise).
///
/// Cart-level rejections are deliberately NOT part of this diff: they render on the
/// visible cart-error banner, which carries role="alert" itself, so feeding the
/// same text into the sr-only alert span would announce it twice
/// (bug-cart-stock-rejection-not-announced).
/// </summary>
public static class CartLiveRegionAnnouncer
{
    public const string RemovedMessage = "Artículo eliminado del carrito.";
    public const string QuantityUpdatedMessage = "Cantidad actualizada.";

    /// <summary>
    /// Cart-state count announcement for a count increase (OpenSpec
    /// update-toast-a11y-and-cleanup): the live region reports the new cart size
    /// and never repeats the visible toast's "added" text (the toast is the single
    /// live-channel announcer of the success feedback).
    /// </summary>
    public static string CountMessage(int count)
        => count == 1 ? "Carrito: 1 artículo." : $"Carrito: {count} artículos.";

    /// <summary>
    /// Computes the live-region messages for a cart state transition.
    /// Returns the polite status message (empty when nothing changed), the
    /// assertive alert message (the display message of the first new or changed
    /// line error, empty when none) and the product the alert belongs to, so the
    /// caller can keep the announcement on screen while that error is still
    /// unresolved and blank it once it is not.
    /// </summary>
    public static (string StatusMessage, string AlertMessage, Guid? AlertProductId) ComputeLiveMessages(
        int previousCount,
        IReadOnlyDictionary<Guid, CartLineError> previousErrors,
        int newCount,
        IReadOnlyDictionary<Guid, CartLineError> newErrors)
    {
        bool IsNewOrChanged(KeyValuePair<Guid, CartLineError> error)
            => !previousErrors.TryGetValue(error.Key, out var previous) || previous != error.Value;

        var alertMessage = string.Empty;
        Guid? alertProductId = null;
        foreach (var error in newErrors)
        {
            if (!IsNewOrChanged(error))
                continue;

            alertMessage = error.Value.DisplayMessage;
            alertProductId = error.Key;
            break;
        }

        // A key present before and gone now is a resolved line error: the
        // forward diff above never sees it, so it is detected explicitly. It
        // changes nothing on the alert channel but is still a real transition.
        var hasRemovedErrors = previousErrors.Keys.Any(key => !newErrors.ContainsKey(key));

        var statusMessage = newCount switch
        {
            var n when n < previousCount => RemovedMessage,
            var n when n > previousCount => CountMessage(n),
            // Same count, and a rejection is landing on the assertive channel:
            // "Cantidad actualizada." would state the opposite of what the server
            // just did (it refused the change), so the polite channel says nothing
            // new and keeps its last — still accurate — announcement
            // (bug-cart-stock-rejection-not-announced).
            _ when alertProductId is not null => string.Empty,
            // Same count: a resolved line error announces the quantity update; an
            // identical error set leaves the prior announcement accurate, so
            // re-announcing it would be noise.
            _ when hasRemovedErrors => QuantityUpdatedMessage,
            _ => string.Empty
        };

        return (statusMessage, alertMessage, alertProductId);
    }
}
