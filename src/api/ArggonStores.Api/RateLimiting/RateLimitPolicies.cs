namespace ArggonStores.Api.RateLimiting;

/// <summary>
/// Canonical names of the rate limiting policies registered by
/// <see cref="RateLimiterPolicyExtensions.AddAppRateLimiting"/>. Referenced from
/// <c>[EnableRateLimiting]</c> attributes and the registration itself so a typo
/// fails at compile time instead of at the first request (task-issue-6).
/// </summary>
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

    /// <summary>#1093 S4 / F15 — per-principal budget on PlatformAdmin state-changing routes.</summary>
    public const string PlatformAdminWrite = "PlatformAdminWritePolicy";

    /// <summary>Fallback policy reported on rejections when the endpoint carries no explicit policy.</summary>
    public const string Default = Login;
}

/// <summary>
/// Canonical name shared by the <c>ResponseCache</c> cache profile
/// (<c>MvcOptions.CacheProfiles</c>) and the server-side OutputCache policy.
/// Both must stay a single literal so the Cache-Control headers and the
/// server-side TTL never diverge (task-issue-6).
/// </summary>
internal static class CachePolicies
{
    public const string PublicRead = "PublicRead";
}
