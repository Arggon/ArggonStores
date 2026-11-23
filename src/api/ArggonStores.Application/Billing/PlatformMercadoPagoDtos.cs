namespace ArggonStores.Application.Billing;


public sealed record PlatformPreapprovalCreateRequest(
    string ExternalReference,
    decimal AmountArs,
    string Currency,
    string Reason,
    string? PayerEmail,
    string? BackUrl,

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





public abstract record PlatformPreapprovalGetResult
{
    private PlatformPreapprovalGetResult() { }


    public sealed record NotFound : PlatformPreapprovalGetResult
    {
        public static NotFound Instance { get; } = new();
    }


    public sealed record Invalid : PlatformPreapprovalGetResult
    {
        public static Invalid Instance { get; } = new();
    }


    public sealed record Found(PlatformPreapprovalSnapshot Snapshot) : PlatformPreapprovalGetResult;

    public PlatformPreapprovalSnapshot? SnapshotOrNull() =>
        this is Found found ? found.Snapshot : null;
}







public sealed class PlatformPaymentSnapshot
{
    public required string Id { get; init; }

    public required string Status { get; init; }

    public required string InvoiceStatus { get; init; }
    public required string PreapprovalId { get; init; }
    public required string ExternalReference { get; init; }
    public decimal TransactionAmount { get; init; }
    public string CurrencyId { get; init; } = "ARS";
    public string? StatusDetail { get; init; }

    public string? NestedPaymentId { get; init; }
}


public static class PlatformSubscriptionWebhookMatrix
{
    public const string Provider = "MercadoPago.Subscription";

    public static readonly HashSet<string> AllowlistedTopics = new(StringComparer.OrdinalIgnoreCase)
    {
        "subscription_preapproval",
        "subscription_authorized_payment",
    };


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

    public string? RefundId { get; init; }

    public string? ErrorCode { get; init; }

    public string? PaymentId { get; init; }

    public decimal? RefundedTotalArs { get; init; }

    public decimal? RequestedAmountArs { get; init; }
}


public static class PlatformRefundAmountGuard
{
    public const decimal AmountToleranceArs = 0.01m;





    public const string InFlightUnknownErrorCode = "mp-refund-in-flight";






    public const string NonPositiveRemainingErrorCode = "mp-refund-remaining-unknown";








    public static PlatformRefundOutcome? ClassifyExistingRefundTotal(
        decimal chargeAmountArs,
        decimal refundedTotalArs,
        bool hasCountedRefunds = false) =>
        ClassifyExistingRefundTotal(
            chargeAmountArs,
            approvedTotalArs: refundedTotalArs,
            inFlightTotalArs: 0m,
            hasCountedRefunds);

    public static PlatformRefundOutcome? ClassifyExistingRefundTotal(
        decimal chargeAmountArs,
        decimal approvedTotalArs,
        decimal inFlightTotalArs,
        bool hasCountedRefunds = false)
    {
        if (chargeAmountArs <= 0)
            return null;
        var counted = approvedTotalArs + inFlightTotalArs;
        if (counted <= 0)
            return hasCountedRefunds ? PlatformRefundOutcome.Unknown : null;
        if (approvedTotalArs + AmountToleranceArs >= chargeAmountArs)
            return PlatformRefundOutcome.AlreadyRefunded;
        if (inFlightTotalArs > 0m)
            return PlatformRefundOutcome.Unknown;
        return null;
    }




    public static PlatformRefundOutcome ClassifyNonPositiveRemaining() =>
        PlatformRefundOutcome.Unknown;

    public static decimal RemainingRefundableArs(decimal chargeAmountArs, decimal refundedTotalArs)
    {
        var remaining = chargeAmountArs - Math.Max(0m, refundedTotalArs);
        return remaining < 0m ? 0m : remaining;
    }
}
