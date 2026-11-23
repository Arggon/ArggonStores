namespace ArggonStores.Web.Services;















public static class CartLiveRegionAnnouncer
{
    public const string RemovedMessage = "Artículo eliminado del carrito.";
    public const string QuantityUpdatedMessage = "Cantidad actualizada.";







    public static string CountMessage(int count)
        => count == 1 ? "Carrito: 1 artículo." : $"Carrito: {count} artículos.";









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




        var hasRemovedErrors = previousErrors.Keys.Any(key => !newErrors.ContainsKey(key));

        var statusMessage = newCount switch
        {
            var n when n < previousCount => RemovedMessage,
            var n when n > previousCount => CountMessage(n),





            _ when alertProductId is not null => string.Empty,



            _ when hasRemovedErrors => QuantityUpdatedMessage,
            _ => string.Empty
        };

        return (statusMessage, alertMessage, alertProductId);
    }
}
