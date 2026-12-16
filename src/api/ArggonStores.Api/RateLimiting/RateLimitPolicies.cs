namespace ArggonStores.Api.RateLimiting;

internal static class RateLimitPolicies
{
    public const string Login = "LoginPolicy";
    public const string SessionRefresh = "SessionRefreshPolicy";
    public const string Register = "RegisterPolicy";
    public const string PaymentPreference = "PaymentPreferencePolicy";
    public const string Cart = "CartPolicy";
    public const string Order = "OrderPolicy";
    public const string StorefrontPaymentPreference = "StorefrontPaymentPreferencePolicy";
    public const string Antiforgery = "AntiforgeryPolicy";
    public const string PublicRead = "PublicReadPolicy";
    public const string AuthenticatedApi = "AuthenticatedApiPolicy";
    public const string Webhook = "WebhookPolicy";
    public const string DataExport = "DataExportPolicy";
    public const string BillingPreapproval = "BillingPreapprovalPolicy";
    public const string GuestDataRights = "GuestDataRightsPolicy";

    public const string Default = Login;
}

internal static class CachePolicies
{
    public const string PublicRead = "PublicRead";
}
