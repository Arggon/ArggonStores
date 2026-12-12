namespace ArggonStores.Api.Maintenance;

internal static class AtRestProtection
{
    internal const string Certificate = "certificate";
    internal const string Clear = "clear";
    internal const string Unknown = "unknown";
}

internal sealed record DataProtectionKeyRotationKey
{
    public Guid Id { get; init; }

    public string? File { get; init; }

    public string? CreatedAtUtc { get; init; }

    public string? ActivatedAtUtc { get; init; }

    public string? ExpiresAtUtc { get; init; }

    public bool Revoked { get; init; }

    public string AtRest { get; init; } = AtRestProtection.Unknown;
}

internal sealed record UnloadedKeyFile
{
    public string File { get; init; } = string.Empty;

    public string? Id { get; init; }

    public string AtRest { get; init; } = AtRestProtection.Unknown;
}

internal sealed class ProtectedValueCounts
{
    public int NonEmpty { get; set; }

    public int Decrypt { get; set; }

    public int NotDecrypting => NonEmpty - Decrypt;

    public int OnProtectingKey { get; set; }

    public int OnCertificateKeys { get; set; }

    public Dictionary<string, int> KeyIds { get; } = new(StringComparer.Ordinal);
}

internal sealed record ProtectedValueSummary
{
    public ProtectedValueCounts MercadoPagoAccessTokenEncrypted { get; init; } = new();

    public ProtectedValueCounts MercadoPagoWebhookSecretEncrypted { get; init; } = new();

    public ProtectedValueCounts MercadoPagoRefreshTokenEncrypted { get; init; } = new();

    public ProtectedValueCounts FederationApiKeyEncrypted { get; init; } = new();

    public ProtectedValueCounts Total { get; init; } = new();
}

internal sealed record ProtectedValueFailure(string StoreId, string Column, string Reason);

internal sealed record ProtectedValueFailureSummary
{
    public int Count { get; init; }

    public List<string> StoreIds { get; init; } = [];

    public List<ProtectedValueFailure> Items { get; init; } = [];
}

internal sealed record MercadoPagoStoreCheck(string StoreId, int? HttpStatus, bool? IdMatches, string? Error);

internal sealed record MercadoPagoVerification
{
    public bool Checked { get; init; }

    public bool Skipped { get; init; }

    public List<MercadoPagoStoreCheck> Stores { get; init; } = [];
}

internal sealed record AntiforgeryVerification(bool Checked, bool? RoundTrip, string? KeyId);

internal sealed record RotationError(string Type, string Message);

internal sealed class DataProtectionKeyRotationReport
{
    public string Phase { get; set; } = string.Empty;

    public string Outcome { get; set; } = string.Empty;

    public int ExitCode { get; set; }

    public bool? Verified { get; set; }

    public string GeneratedAtUtc { get; set; } = string.Empty;

    public RotationError? Error { get; set; }

    public string? KeyDirectory { get; set; }

    public bool CertificateConfigured { get; set; }

    public List<DataProtectionKeyRotationKey> Keys { get; set; } = [];

    public List<UnloadedKeyFile> UnloadedKeyFiles { get; set; } = [];

    public string? ProtectingKeyId { get; set; }

    public string? ProtectingKeyAtRest { get; set; }


    public List<string> ClearKeyIds { get; set; } = [];

    public string? CreatedKeyId { get; set; }

    public string? ReusedKeyId { get; set; }

    public int? NewKeyLifetimeDays { get; set; }

    public ProtectedValueSummary Values { get; set; } = new();

    public int? Reprotected { get; set; }

    public int? CompareAndSwapRetries { get; set; }

    public ProtectedValueFailureSummary Failures { get; set; } = new();

    public List<string> ClearKeysStillNamed { get; set; } = [];

    public bool? Retire { get; set; }

    public List<string> RemovedFiles { get; set; } = [];

    public List<string> ClearKeysLeft { get; set; } = [];

    public MercadoPagoVerification MercadoPago { get; set; } = new() { Skipped = true };

    public AntiforgeryVerification Antiforgery { get; set; } = new(false, null, null);
}
