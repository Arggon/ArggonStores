namespace ArggonStores.Web.Services;






















public static class PosCartLiveRegionAnnouncer
{

    public const string CartEmptyMessage = "Carrito vacío.";








    public const string StockCapAdjustedMessage = "Stock insuficiente: la cantidad se ajustó al máximo disponible.";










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



        return newTotal != previousTotal
            ? WithTotal(CartLiveRegionAnnouncer.QuantityUpdatedMessage, newTotalDisplay)
            : string.Empty;
    }

    private static string WithTotal(string message, string totalDisplay)
        => $"{message} Total: {totalDisplay}.";
}
