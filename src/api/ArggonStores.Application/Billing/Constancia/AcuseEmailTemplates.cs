namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// B1 cancel acuse email template keys and subjects (#1005b / Legal).
/// Kept outside the stored-constancia template allowlist (#1181 owns that).
/// </summary>
public static class AcuseEmailTemplates
{
    /// <summary>Email send MessageType / idempotency prefix — not a constancia ContentBody key.</summary>
    public const string MessageType = "acuse";

    public const string TemplateKey = "acuse.pedido.v1";

    public const string EmbeddedResourceName =
        "ArggonStores.Application.Billing.Constancia.acuse-pedido.es-AR.md";

    /// <summary>
    /// Default relative path for the Mi suscripción deep link. Must match the SPA route declared by
    /// <c>@page "/inventory/subscription"</c> in Pages/Subscription.razor.
    /// </summary>
    public const string DefaultMiSuscripcionPath = "/inventory/subscription";

    /// <summary>Base key (attempt 0). Architect H8: Failed retries use <see cref="IdempotencyKeyFor(string,string,int)"/>.</summary>
    public static string IdempotencyKeyFor(string tramiteId, string kind) =>
        IdempotencyKeyFor(tramiteId, kind, retryAttempt: 0);

    /// <summary>
    /// ACS Repeatability-Request-ID. After a terminal Failed, use a new attempt
    /// (<c>…:retry-{n}</c>) so ACS does not replay the original failed result inside its window.
    /// </summary>
    public static string IdempotencyKeyFor(string tramiteId, string kind, int retryAttempt)
    {
        var bas = $"{MessageType}:{tramiteId.Trim()}:{kind.Trim()}";
        return retryAttempt <= 0 ? bas : $"{bas}:retry-{retryAttempt}";
    }

    /// <summary>Parse tramiteId from <c>acuse:{tramite}:{kind}</c> or <c>…:retry-n</c>.</summary>
    public static bool TryParseTramiteId(string idempotencyKey, out string tramiteId)
    {
        tramiteId = string.Empty;
        var parts = idempotencyKey.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !string.Equals(parts[0], MessageType, StringComparison.Ordinal))
            return false;
        tramiteId = parts[1];
        return !string.IsNullOrWhiteSpace(tramiteId);
    }


    /// <summary>Strip <c>:retry-n</c> suffix; identity for attempt 0.</summary>
    public static string BaseKey(string idempotencyKey)
    {
        var marker = ":retry-";
        var idx = idempotencyKey.LastIndexOf(marker, StringComparison.Ordinal);
        return idx < 0 ? idempotencyKey : idempotencyKey[..idx];
    }

    /// <summary>0 for base key; n for <c>:retry-n</c> suffix.</summary>
    public static int ParseRetryAttempt(string idempotencyKey)
    {
        var marker = ":retry-";
        var idx = idempotencyKey.LastIndexOf(marker, StringComparison.Ordinal);
        if (idx < 0)
            return 0;
        return int.TryParse(idempotencyKey[(idx + marker.Length)..], out var n) && n > 0 ? n : 0;
    }

    public static string SubjectFor(string kind, string tramiteId) =>
        $"Recibimos tu pedido de {kind.Trim()} — {tramiteId.Trim()}";
}
