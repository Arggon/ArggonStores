using System.Text.RegularExpressions;

namespace ArggonStores.Domain.ValueObjects;

/// <summary>
/// Store subdomain rule (#766): 3-63 chars of lowercase a-z, 0-9 and single hyphens, no
/// leading or trailing hyphen, and not a reserved name. Input is normalized (trim +
/// lowercase) first, so the reserved check is case-insensitive.
/// </summary>
public static class StoreSubdomain
{
    public const int MinLength = 3;
    public const int MaxLength = 63;

    public const string InvalidFormatMessage = "El subdominio tiene que tener entre 3 y 63 caracteres: letras minúsculas, números y guiones (sin guiones al principio, al final ni dobles).";

    public const string ReservedMessage = "Ese subdominio está reservado. Elegí otro.";

    private static readonly Regex Format = new(
        @"^(?!.*--)[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$",
        RegexOptions.CultureInvariant);

    /// <summary>Names that would collide with platform hosts, routes or ops endpoints.</summary>
    public static readonly IReadOnlySet<string> Reserved = new HashSet<string>(StringComparer.Ordinal)
    {
        "www", "api", "admin", "app", "mail", "email", "smtp", "imap", "pop", "ftp", "sftp",
        "static", "cdn", "assets", "media", "img", "images", "files", "uploads",
        "auth", "login", "logout", "signin", "signup", "register", "account", "accounts", "oauth", "sso",
        "status", "health", "metrics", "dashboard", "manager", "pos", "marketplace", "storefront", "store", "stores",
        "support", "help", "docs", "blog", "news", "legal", "terms", "privacy",
        "dev", "staging", "stage", "test", "testing", "qa", "demo", "sandbox", "preview", "beta", "prod", "production",
        "root", "system", "internal", "webhook", "webhooks", "hubs", "ws", "ns1", "ns2", "localhost", "autodiscover", "autoconfig", "mta-sts", "billing", "payments", "checkout",
    };

    public static string Normalize(string subdomain) => subdomain.Trim().ToLowerInvariant();

    /// <summary>Returns null when <paramref name="normalized"/> is valid, otherwise the error message.</summary>
    public static string? Validate(string normalized)
    {
        if (!Format.IsMatch(normalized))
            return InvalidFormatMessage;

        return Reserved.Contains(normalized) ? ReservedMessage : null;
    }
}
