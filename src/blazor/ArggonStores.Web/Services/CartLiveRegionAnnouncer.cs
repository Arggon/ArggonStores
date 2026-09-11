namespace ArggonStores.Web.Services;

/// <summary>
/// Pure announcement logic for the StorefrontCartAside live region (OpenSpec
/// structured-error-codes-cart-stock-rejections, task 4.1). Diffing lives here so
/// it is unit-testable without a DOM. Messages are only produced for actual
/// transitions: errors are diffed by identity AND content (a replaced error with
/// an unchanged line count still announces assertively), and an unchanged count
/// with unchanged errors produces no "Cantidad actualizada" status (the prior
/// announcement content is still on screen, so re-announcing it is noise).
/// </summary>
public static class CartLiveRegionAnnouncer
{
    public const string RemovedMessage = "Artículo eliminado del carrito.";
    public const string AddedMessage = "Producto agregado al carrito.";
    public const string QuantityUpdatedMessage = "Cantidad actualizada.";

    /// <summary>
    /// Computes the live-region messages for a cart state transition.
    /// Returns the polite status message (empty when nothing changed) and the
    /// assertive alert message (the display message of the first new or changed
    /// line error, empty when none).
    /// </summary>
    public static (string StatusMessage, string AlertMessage) ComputeLiveMessages(
        int previousCount,
        IReadOnlyDictionary<Guid, CartLineError> previousErrors,
        int newCount,
        IReadOnlyDictionary<Guid, CartLineError> newErrors)
    {
        var alertMessage = newErrors
            .FirstOrDefault(e => !previousErrors.TryGetValue(e.Key, out var previous) || previous != e.Value)
            .Value?.DisplayMessage ?? string.Empty;

        var statusMessage = newCount switch
        {
            var n when n < previousCount => RemovedMessage,
            var n when n > previousCount => AddedMessage,
            // Same count and same error content: nothing new to announce.
            _ when alertMessage.Length == 0 && ErrorsEqual(previousErrors, newErrors) => string.Empty,
            _ => QuantityUpdatedMessage
        };

        return (statusMessage, alertMessage);
    }

    private static bool ErrorsEqual(
        IReadOnlyDictionary<Guid, CartLineError> previousErrors,
        IReadOnlyDictionary<Guid, CartLineError> newErrors)
        => previousErrors.Count == newErrors.Count
            && newErrors.All(e => previousErrors.TryGetValue(e.Key, out var previous) && previous == e.Value);
}
