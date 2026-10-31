namespace ArggonStores.Application.Billing;

/// <summary>Server-side create payload. Amount always comes from the plan row, never the client.</summary>
public sealed record PlatformPreapprovalCreateRequest(
    string ExternalReference,
    decimal AmountArs,
    string Currency,
    string Reason,
    string? PayerEmail,
    string? BackUrl,
    /// <summary>Stable MP <c>X-Idempotency-Key</c> value, e.g. <c>preapproval:{external_reference}</c>.</summary>
    string IdempotencyKey);

public sealed record PlatformPreapprovalCreateResult(
    string PreapprovalId,
    string InitPoint,
    string Status,
    string ExternalReference);

public sealed class PlatformPreapprovalSnapshot
{
    public required string Id { get; init; }
    public required string Status { get; set; }
    public required string ExternalReference { get; init; }
    public decimal AutoRecurringAmount { get; init; }
    public string CurrencyId { get; init; } = "ARS";
    public string? InitPoint { get; init; }
}

public sealed class PlatformPaymentSnapshot
{
    public required string Id { get; init; }
    public required string Status { get; init; }
    public required string PreapprovalId { get; init; }
    public required string ExternalReference { get; init; }
    public decimal TransactionAmount { get; init; }
    public string CurrencyId { get; init; } = "ARS";
    public string? StatusDetail { get; init; }
}
