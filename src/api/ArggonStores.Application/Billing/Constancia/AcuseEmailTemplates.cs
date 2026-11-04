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

    /// <summary>Default relative path for Mi suscripción deep link.</summary>
    public const string DefaultMiSuscripcionPath = "/app/billing/subscription";

    public static string IdempotencyKeyFor(string tramiteId, string kind) =>
        $"{MessageType}:{tramiteId.Trim()}:{kind.Trim()}";

    public static string SubjectFor(string kind, string tramiteId) =>
        $"Recibimos tu pedido de {kind.Trim()} — {tramiteId.Trim()}";
}
