namespace ArggonStores.Application.Billing.Constancia;





public static class AcuseEmailTemplates
{

    public const string MessageType = "acuse";

    public const string TemplateKey = "acuse.pedido.v1";

    public const string EmbeddedResourceName =
        "ArggonStores.Application.Billing.Constancia.acuse-pedido.es-AR.md";





    public const string DefaultMiSuscripcionPath = "/inventory/subscription";


    public static string IdempotencyKeyFor(string tramiteId, string kind) =>
        IdempotencyKeyFor(tramiteId, kind, retryAttempt: 0);





    public static string IdempotencyKeyFor(string tramiteId, string kind, int retryAttempt)
    {
        var bas = $"{MessageType}:{tramiteId.Trim()}:{kind.Trim()}";
        return retryAttempt <= 0 ? bas : $"{bas}:retry-{retryAttempt}";
    }


    public static bool TryParseTramiteId(string idempotencyKey, out string tramiteId)
    {
        tramiteId = string.Empty;
        var parts = idempotencyKey.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !string.Equals(parts[0], MessageType, StringComparison.Ordinal))
            return false;
        tramiteId = parts[1];
        return !string.IsNullOrWhiteSpace(tramiteId);
    }



    public static string BaseKey(string idempotencyKey)
    {
        var marker = ":retry-";
        var idx = idempotencyKey.LastIndexOf(marker, StringComparison.Ordinal);
        return idx < 0 ? idempotencyKey : idempotencyKey[..idx];
    }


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
