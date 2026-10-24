using System.Text.RegularExpressions;

namespace ArggonStores.Shared.Store;

/// <summary>
/// Store subdomain rule (#766): 3-63 chars of lowercase a-z, 0-9 and single hyphens, no
/// leading or trailing hyphen, and not a reserved name. Input is normalized (trim +
/// lowercase) first, so the reserved check is case-insensitive. Lives in Shared so the API
/// and the Manager form (StoreDetails) show the same voseo copy.
/// </summary>
public static class StoreSubdomain
{
    public const int MinLength = 3;
    public const int MaxLength = 63;

    public const string TooShortMessage = "El subdominio tiene que tener al menos 3 caracteres. Probá con un nombre más largo.";

    public const string TooLongMessage = "El subdominio puede tener hasta 63 caracteres. Probá con un nombre más corto.";

    public const string InvalidCharactersMessage = "El subdominio solo puede tener letras minúsculas, números y guiones, sin guiones al principio, al final ni dobles. Corregilo y probá de nuevo.";

    public const string ReservedMessage = "Ese nombre está reservado. Elegí otro.";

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
        if (normalized.Length < MinLength)
            return TooShortMessage;
        if (normalized.Length > MaxLength)
            return TooLongMessage;
        if (!Format.IsMatch(normalized))
            return InvalidCharactersMessage;

        return Reserved.Contains(normalized) ? ReservedMessage : null;
    }
}
