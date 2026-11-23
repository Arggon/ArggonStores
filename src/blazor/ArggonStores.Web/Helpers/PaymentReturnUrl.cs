using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;

namespace ArggonStores.Web.Helpers;







public static class PaymentReturnUrl
{
    public static readonly HashSet<string> QueryKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "orderId",
        "paymentStatus",
        "collection_id",
        "collection_status",
        "payment_id",
        "status",
        "external_reference",
        "payment_type",
        "merchant_order_id",
        "preference_id",
        "site_id",
        "processing_mode",
        "merchant_account_id",
    };





    public static void StripFromNavigation(NavigationManager navigation)
    {
        ArgumentNullException.ThrowIfNull(navigation);

        var uri = navigation.ToAbsoluteUri(navigation.Uri);
        var query = QueryHelpers.ParseQuery(uri.Query);
        var remainingParams = query
            .Where(kvp => !QueryKeys.Contains(kvp.Key))
            .ToDictionary(kvp => kvp.Key, kvp => (string?)kvp.Value.ToString());
        var cleanUrl = QueryHelpers.AddQueryString(uri.GetLeftPart(UriPartial.Path), remainingParams);
        if (cleanUrl != navigation.Uri)
        {
            navigation.NavigateTo(cleanUrl, forceLoad: false, replace: true);
        }
    }

    public static string ReceiptStorageKey(string subdomain) =>
        $"storefront_payment_receipt_{subdomain}";
}
