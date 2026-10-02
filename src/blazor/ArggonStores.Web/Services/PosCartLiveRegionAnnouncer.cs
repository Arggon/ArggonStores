namespace ArggonStores.Web.Services;

/// <summary>
/// Pure announcement logic for the POS cart live region (task-pos-cart-live-regions),
/// reusing the storefront announcer pattern: the diffing lives here so it is
/// unit-testable without a DOM (the <see cref="CartLiveRegionAnnouncer"/> contract),
/// and the wording is composed from <see cref="CartLiveRegionAnnouncer"/>'s shared
/// messages so POS and storefront announce the same events with the same copy.
///
/// The POS cart has no server-synced line errors (PosCartState is local-only; its
/// add refusals surface on the page-level error toast, whose role="alert" is the
/// single assertive announcer for them — deliberately not duplicated here), so the
/// diff is count + total: an add raises the line count, a removal lowers it, a
/// quantity edit changes the total with the count unchanged, and every other
/// OnChange (selection moves, no-op notifications) changes neither — announcing
/// nothing keeps the prior announcement accurate instead of repeating noise.
///
/// A count that reaches zero announces "Carrito vacío." rather than the singular
/// removal message: the diff cannot tell removing the last line from clearing a
/// multi-line cart ("Vaciar Carrito"), and the empty-cart wording is accurate for
/// both. The current total rides along on the other messages so every mutation
/// also reports the new money figure (acceptance: add/remove/quantity/total).
/// </summary>
public static class PosCartLiveRegionAnnouncer
{
    /// <summary>Count reached zero: the last line was removed or the cart was cleared.</summary>
    public const string CartEmptyMessage = "Carrito vacío.";

    /// <summary>
    /// A typed quantity above the line's stock cap was adjusted down by
    /// PosCartState's clamp (the quantity-update path clamps where the add path
    /// refuses with the "Producto sin stock" toast). Announced on the assertive
    /// channel; the committed value itself is visible in the line's input, so the
    /// message names the adjustment without repeating the number.
    /// </summary>
    public const string StockCapAdjustedMessage = "Stock insuficiente: la cantidad se ajustó al máximo disponible.";

    /// <summary>
    /// Computes the polite status message for a cart transition. Returns the
    /// composed announcement, or empty when nothing meaningful changed (an empty
    /// result means "no new announcement": the owning component leaves the prior
    /// message on screen, mirroring <see cref="CartLiveRegionAnnouncer.ComputeLiveMessages"/>'s
    /// empty-status contract). <paramref name="newTotalDisplay"/> is the caller's
    /// FormatMoney rendering of <paramref name="newTotal"/>, so the money copy has
    /// exactly one source and this helper stays a pure string function.
    /// </summary>
    public static string ComputeStatusMessage(
        int previousCount,
        decimal previousTotal,
        int newCount,
        decimal newTotal,
        string newTotalDisplay)
    {
        if (newCount < previousCount)
        {
            return newCount == 0
                ? CartEmptyMessage
                : WithTotal(CartLiveRegionAnnouncer.RemovedMessage, newTotalDisplay);
        }

        if (newCount > previousCount)
        {
            return WithTotal(CartLiveRegionAnnouncer.CountMessage(newCount), newTotalDisplay);
        }

        // Same count with a changed total is a quantity edit (units or weight);
        // same count with the same total changes nothing worth announcing.
        return newTotal != previousTotal
            ? WithTotal(CartLiveRegionAnnouncer.QuantityUpdatedMessage, newTotalDisplay)
            : string.Empty;
    }

    private static string WithTotal(string message, string totalDisplay)
        => $"{message} Total: {totalDisplay}.";
}
