using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;

namespace ArggonStores.Web.Helpers;

/// <summary>
/// Shared cleanup for Mercado Pago (and our own) payment-return query keys on
/// storefront and account order URLs (Security P3 #887 / #898). A shared or
/// bookmarked URL must not keep payment_id / collection_status / preference_id
/// in history or referrer.
/// </summary>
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

    /// <summary>
    /// Drop every known payment-return query key; keep unrelated params (e.g. page).
    /// Replace-state navigation — no new history entry. No-op when nothing to strip.
    /// </summary>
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
