using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Mutable state machine for one automatic Mercado Pago refund of a
/// <see cref="SubscriptionCharge"/> marked <c>RefundPending</c> (#1210).
/// IdempotencyKey is stable per charge so retries never mint a second MP refund.
/// </summary>
public sealed class SubscriptionChargeRefundAttempt : ITenantScoped
{
    public const int IdempotencyKeyMaxLength = 128;
    public const int ProviderPaymentIdMaxLength = 128;
    public const int MpRefundIdMaxLength = 128;
    public const int ErrorCodeMaxLength = 64;

    private SubscriptionChargeRefundAttempt()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid SubscriptionChargeId { get; private set; }
    public Guid? CancellationRequestId { get; private set; }
    public string ProviderPaymentId { get; private set; } = string.Empty;
    public string IdempotencyKey { get; private set; } = string.Empty;
    public decimal AmountArs { get; private set; }
    public SubscriptionChargeRefundAttemptStatus Status { get; private set; }
    public string? MpRefundId { get; private set; }
    public string? ErrorCode { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? RequestedAt { get; private set; }
    public DateTime? SettledAt { get; private set; }
    /// <summary>How many times MP returned Failed for this attempt (Finance N2 retry cap).</summary>
    public int FailureCount { get; private set; }

    public static string BuildIdempotencyKey(Guid chargeId) =>
        "arrep-refund:" + chargeId.ToString("N");

    public static SubscriptionChargeRefundAttempt CreatePending(
        Guid storeId,
        Guid subscriptionChargeId,
        string providerPaymentId,
        decimal amountArs,
        DateTime utcNow,
        Guid? cancellationRequestId = null,
        Guid? id = null)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("StoreId is required.");
        if (subscriptionChargeId == Guid.Empty)
            throw new DomainValidationException("SubscriptionChargeId is required.");
        if (string.IsNullOrWhiteSpace(providerPaymentId))
            throw new DomainValidationException("ProviderPaymentId is required.");
        if (amountArs <= 0)
            throw new DomainValidationException("AmountArs must be positive.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var paymentId = providerPaymentId.Trim();
        if (paymentId.Length > ProviderPaymentIdMaxLength)
            throw new DomainValidationException($"ProviderPaymentId must be ≤{ProviderPaymentIdMaxLength}.");

        return new SubscriptionChargeRefundAttempt
        {
            Id = id ?? Guid.NewGuid(),
            StoreId = storeId,
            SubscriptionChargeId = subscriptionChargeId,
            CancellationRequestId = cancellationRequestId,
            ProviderPaymentId = paymentId,
            IdempotencyKey = BuildIdempotencyKey(subscriptionChargeId),
            AmountArs = amountArs,
            Status = SubscriptionChargeRefundAttemptStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public void MarkRequested(DateTime utcNow)
    {
        // Failed may retry; Requested is a no-op (tracker skips calling us when already Requested).
        if (Status is SubscriptionChargeRefundAttemptStatus.Requested)
            return;
        EnsureTransition(
            SubscriptionChargeRefundAttemptStatus.Pending,
            SubscriptionChargeRefundAttemptStatus.Failed,
            SubscriptionChargeRefundAttemptStatus.Unknown);
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        Status = SubscriptionChargeRefundAttemptStatus.Requested;
        RequestedAt ??= now;
        UpdatedAt = now;
        ErrorCode = null;
    }

    public void MarkSucceeded(string mpRefundId, DateTime utcNow)
    {
        if (Status is SubscriptionChargeRefundAttemptStatus.Succeeded)
            return;
        if (Status is not (SubscriptionChargeRefundAttemptStatus.Requested or SubscriptionChargeRefundAttemptStatus.Unknown))
            throw new DomainValidationException($"Cannot mark Succeeded from {Status}.");
        if (string.IsNullOrWhiteSpace(mpRefundId))
            throw new DomainValidationException("MpRefundId is required on Succeeded.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        Status = SubscriptionChargeRefundAttemptStatus.Succeeded;
        MpRefundId = mpRefundId.Trim();
        if (MpRefundId.Length > MpRefundIdMaxLength)
            throw new DomainValidationException($"MpRefundId must be ≤{MpRefundIdMaxLength}.");
        SettledAt = now;
        UpdatedAt = now;
        ErrorCode = null;
    }

    public void MarkFailed(string errorCode, DateTime utcNow)
    {
        if (Status is SubscriptionChargeRefundAttemptStatus.Succeeded)
            throw new DomainValidationException("Cannot mark Failed after Succeeded.");
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        Status = SubscriptionChargeRefundAttemptStatus.Failed;
        ErrorCode = SanitizeError(errorCode);
        FailureCount++;
        SettledAt = now;
        UpdatedAt = now;
    }

    public void MarkUnknown(string? errorCode, DateTime utcNow)
    {
        if (Status is SubscriptionChargeRefundAttemptStatus.Succeeded)
            throw new DomainValidationException("Cannot mark Unknown after Succeeded.");
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        Status = SubscriptionChargeRefundAttemptStatus.Unknown;
        ErrorCode = SanitizeError(errorCode);
        UpdatedAt = now;
    }

    private void EnsureTransition(params SubscriptionChargeRefundAttemptStatus[] allowedFrom)
    {
        if (Array.IndexOf(allowedFrom, Status) < 0)
            throw new DomainValidationException($"Cannot transition from {Status}.");
    }

    private static string? SanitizeError(string? errorCode)
    {
        if (string.IsNullOrWhiteSpace(errorCode))
            return null;
        var trimmed = errorCode.Trim();
        if (trimmed.Length > ErrorCodeMaxLength)
            trimmed = trimmed[..ErrorCodeMaxLength];
        // Never persist raw payloads / tokens — keep short opaque codes only.
        return trimmed;
    }
}
