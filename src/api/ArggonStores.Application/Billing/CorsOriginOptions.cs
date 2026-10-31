namespace ArggonStores.Application.Billing;

/// <summary>
/// Cors origins used to allowlist preapproval <c>returnUrl</c> / BackUrl (#973 S3a Security P2-1 / Reviewer M2).
/// Bound from the <c>Cors</c> section (same allowlist as OAuth start).
/// </summary>
public sealed class CorsOriginOptions
{
    public const string SectionName = "Cors";

    public string[] AllowedOrigins { get; set; } = [];

    public bool AllowAnyOrigin { get; set; }
}
