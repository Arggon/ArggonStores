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

/// <summary>
/// Explicit MP preapproval GET outcome (#1264 / Security P2).
/// Do not overload <c>null</c>: empty/malformed Id is <see cref="Invalid"/>, not <see cref="NotFound"/>.
/// </summary>
public abstract record PlatformPreapprovalGetResult
{
    private PlatformPreapprovalGetResult() { }

    /// <summary>Explicit HTTP 404 (or equivalent missing resource).</summary>
    public sealed record NotFound : PlatformPreapprovalGetResult
    {
        public static NotFound Instance { get; } = new();
    }

    /// <summary>SDK returned null body or empty/missing Id — not proof the preapproval is gone.</summary>
    public sealed record Invalid : PlatformPreapprovalGetResult
    {
        public static Invalid Instance { get; } = new();
    }

    /// <summary>Successful GET with a usable snapshot (Id non-empty).</summary>
    public sealed record Found(PlatformPreapprovalSnapshot Snapshot) : PlatformPreapprovalGetResult;

    public PlatformPreapprovalSnapshot? SnapshotOrNull() =>
        this is Found found ? found.Snapshot : null;
}

/// <summary>
/// Authorized-payment (invoice) snapshot for platform subscriptions.
/// <see cref="InvoiceStatus"/> is the MP authorized_payment / invoice status
/// (scheduled | processed | recycling | canceled — no "declined").
/// <see cref="Status"/> is the nested payment.status (approved | rejected | …).
/// </summary>
public sealed class PlatformPaymentSnapshot
{
    public required string Id { get; init; }
    /// <summary>Nested payment.status (approved / rejected / …).</summary>
    public required string Status { get; init; }
    /// <summary>Invoice-level status: scheduled | processed | recycling | canceled.</summary>
    public required string InvoiceStatus { get; init; }
    public required string PreapprovalId { get; init; }
    public required string ExternalReference { get; init; }
    public decimal TransactionAmount { get; init; }
    public string CurrencyId { get; init; } = "ARS";
    public string? StatusDetail { get; init; }
    /// <summary>Nested payment.id when this snapshot came from an authorized_payment (#1210 refunds).</summary>
    public string? NestedPaymentId { get; init; }
}

/// <summary>Pinned MP topic + invoice/payment status matrix for Slice 3b / PD2 (Architect-confirmed).</summary>
public static class PlatformSubscriptionWebhookMatrix
{
    public const string Provider = "MercadoPago.Subscription";

    public static readonly HashSet<string> AllowlistedTopics = new(StringComparer.OrdinalIgnoreCase)
    {
        "subscription_preapproval",
        "subscription_authorized_payment",
    };

    /// <summary>MP authorized_payment / invoice statuses (no "declined").</summary>
    public static readonly HashSet<string> InvoiceStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "scheduled",
        "processed",
        "recycling",
        "canceled",
    };

    public static bool IsPastDueSignal(string invoiceStatus, string nestedPaymentStatus) =>
        string.Equals(invoiceStatus, "recycling", StringComparison.OrdinalIgnoreCase)
        || string.Equals(nestedPaymentStatus, "rejected", StringComparison.OrdinalIgnoreCase);

    public static bool IsApprovedPayment(string nestedPaymentStatus) =>
        string.Equals(nestedPaymentStatus, "approved", StringComparison.OrdinalIgnoreCase);

    public static bool IsPreapprovalCanceled(string preapprovalStatus) =>
        string.Equals(preapprovalStatus, "cancelled", StringComparison.OrdinalIgnoreCase)
        || string.Equals(preapprovalStatus, "canceled", StringComparison.OrdinalIgnoreCase);
}

/// <summary>#1210 typed MP refund outcome for the arrepentimiento worker (no raw payloads).</summary>
public enum PlatformRefundOutcome
{
    Succeeded = 0,
    Failed = 1,
    Unknown = 2,
    AlreadyRefunded = 3,
}

public sealed class PlatformRefundResult
{
    public required PlatformRefundOutcome Outcome { get; init; }
    /// <summary>MP refund id when known (Succeeded / AlreadyRefunded).</summary>
    public string? RefundId { get; init; }
    /// <summary>Short opaque code only — never a token or raw body.</summary>
    public string? ErrorCode { get; init; }
    /// <summary>Nested payment id actually refunded (may differ from authorized_payment id).</summary>
    public string? PaymentId { get; init; }
    /// <summary>Sum of existing MP refund amounts observed (Finance N1/N3).</summary>
    public decimal? RefundedTotalArs { get; init; }
    /// <summary>Amount actually requested on this call after remaining clamp (Finance N1).</summary>
    public decimal? RequestedAmountArs { get; init; }
}

/// <summary>#1210 Finance N3 / Legal: full prior refund only counts as AlreadyRefunded.</summary>
public static class PlatformRefundAmountGuard
{
    public const decimal AmountToleranceArs = 0.01m;

    /// <summary>
    /// When MP already has refunds on the payment: full coverage → AlreadyRefunded;
    /// partial coverage → Failed (not success). A proven zero (empty list) → null
    /// (caller continues). A non-empty counted total that is &lt;= 0 is Unknown
    /// (Security P2 #1281 — do not treat a malformed zero as "no prior refunds").
    /// </summary>
    public static PlatformRefundOutcome? ClassifyExistingRefundTotal(
        decimal chargeAmountArs,
        decimal refundedTotalArs,
        bool hasCountedRefunds = false)
    {
        if (chargeAmountArs <= 0)
            return null;
        if (refundedTotalArs <= 0)
            return hasCountedRefunds ? PlatformRefundOutcome.Unknown : null;
        if (refundedTotalArs + AmountToleranceArs >= chargeAmountArs)
            return PlatformRefundOutcome.AlreadyRefunded;
        return PlatformRefundOutcome.Failed;
    }

    public static decimal RemainingRefundableArs(decimal chargeAmountArs, decimal refundedTotalArs)
    {
        var remaining = chargeAmountArs - Math.Max(0m, refundedTotalArs);
        return remaining < 0m ? 0m : remaining;
    }
}
