using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// ADR-0012 invoice outbox: one row per verified subscription charge. Unique
/// AuthorizedPaymentId; filtered Pending index for the #974 worker claim query.
/// <para>
/// <b>Claim lease on <see cref="UpdatedAt"/>:</b> while <see cref="Status"/> is Pending,
/// <see cref="UpdatedAt"/> is the lease-until instant, not a "last touched" timestamp.
/// Creation leaves it equal to <see cref="CreatedAt"/> (claimable immediately);
/// <see cref="MarkClaimed"/> moves it into the future so a second worker cannot take the
/// row until the lease expires (crash recovery). Terminal rows set it back to the
/// outcome time. Reconcile/SLA queries must use <see cref="CreatedAt"/>.
/// </para>
/// </summary>
public sealed class SubscriptionInvoiceHook : ITenantScoped
{
    public const int LastErrorCodeMaxLength = 64;

    /// <summary>PostgreSQL <c>timestamp</c> precision — keep lease CAS equality stable.</summary>
    public static DateTime TruncateToMicroseconds(DateTime value)
    {
        var utc = DateTime.SpecifyKind(value, DateTimeKind.Utc);
        return new DateTime(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerMicrosecond), DateTimeKind.Utc);
    }

    private SubscriptionInvoiceHook()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid StoreSubscriptionId { get; private set; }
    public string AuthorizedPaymentId { get; private set; } = string.Empty;
    /// <summary>Server-side band fee snapshot from the verified charge (never a client body — threat P5).</summary>
    public decimal AmountArs { get; private set; }
    public SubscriptionInvoiceHookStatus Status { get; private set; }
    public Guid? FiscalDocumentId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    /// <summary>Claim lease marker while Pending; outcome timestamp when terminal. See type remarks.</summary>
    public DateTime UpdatedAt { get; private set; }
    public string? LastErrorCode { get; private set; }

    public static SubscriptionInvoiceHook CreatePending(
        Guid storeId,
        Guid storeSubscriptionId,
        string authorizedPaymentId,
        decimal amountArs,
        DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(authorizedPaymentId))
            throw new DomainValidationException("AuthorizedPaymentId is required.");
        if (amountArs < 0)
            throw new DomainValidationException("AmountArs cannot be negative.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return new SubscriptionInvoiceHook
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            StoreSubscriptionId = storeSubscriptionId,
            AuthorizedPaymentId = authorizedPaymentId.Trim(),
            AmountArs = amountArs,
            Status = SubscriptionInvoiceHookStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    /// <summary>
    /// Takes the claim lease: Pending rows are only claimable while
    /// <see cref="UpdatedAt"/> &lt;= now, so writing the lease-until instant here keeps a
    /// second worker (or a crash-recovery sweep) off the row until it expires.
    /// </summary>
    public void MarkClaimed(DateTime utcNow, TimeSpan leaseDuration)
    {
        if (Status != SubscriptionInvoiceHookStatus.Pending)
            throw new DomainValidationException("Only Pending hooks can be claimed.");
        if (leaseDuration <= TimeSpan.Zero)
            throw new DomainValidationException("Claim lease must be positive.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        UpdatedAt = TruncateToMicroseconds(now + leaseDuration);
    }

    /// <summary>
    /// Marks the hook Issued with the fiscal document the outbox issued for it.
    /// Pending→Issued is the happy path; Failed→Issued is the reconcile-adoption path
    /// (a later CAE adopt for an Unknown invoice must still converge the hook).
    /// </summary>
    public void MarkIssued(Guid fiscalDocumentId, DateTime utcNow)
    {
        if (Status is not (SubscriptionInvoiceHookStatus.Pending or SubscriptionInvoiceHookStatus.Failed))
            throw new DomainValidationException($"Only Pending or Failed hooks can be marked Issued (was {Status}).");
        if (fiscalDocumentId == Guid.Empty)
            throw new DomainValidationException("FiscalDocumentId is required.");

        Status = SubscriptionInvoiceHookStatus.Issued;
        FiscalDocumentId = fiscalDocumentId;
        LastErrorCode = null;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }

    /// <summary>
    /// Extends the claim lease while the worker is still issuing a claimed Pending hook.
    /// Same UpdatedAt lease convention as <see cref="MarkClaimed"/>.
    /// </summary>
    public void RenewLease(DateTime utcNow, TimeSpan leaseDuration)
    {
        if (Status != SubscriptionInvoiceHookStatus.Pending)
            throw new DomainValidationException("Only Pending hooks can renew a claim lease.");
        if (leaseDuration <= TimeSpan.Zero)
            throw new DomainValidationException("Claim lease must be positive.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        UpdatedAt = TruncateToMicroseconds(now + leaseDuration);
    }

    /// <summary>
    /// Ops requeue: Failed → Pending for terminal fail-closed codes that become retryable
    /// after config/data is fixed (issuer seed, receiver CUIT, charge backfill).
    /// </summary>
    public void RequeueFromFailed(DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.Failed)
            throw new DomainValidationException($"Only Failed hooks can be requeued (was {Status}).");
        if (string.IsNullOrWhiteSpace(LastErrorCode) || !IsTerminalFailClosedCode(LastErrorCode))
            throw new DomainValidationException(
                $"Hook error '{LastErrorCode}' is not a requeueable terminal fail-closed code.");

        Status = SubscriptionInvoiceHookStatus.Pending;
        LastErrorCode = null;
        FiscalDocumentId = null;
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        // Claimable immediately (same as CreatePending).
        UpdatedAt = now;
    }

    /// <summary>
    /// Terminal fail-closed codes that cannot self-retry until ops fixes data/config.
    /// Kept in Domain so the outbox and fakes share one allowlist.
    /// </summary>
    public static bool IsTerminalFailClosedCode(string errorCode)
    {
        if (string.IsNullOrWhiteSpace(errorCode))
            return false;
        return errorCode.Trim() switch
        {
            "ISSUER_NOT_CONFIGURED" => true,
            "RECEIVER_CUIT_MISSING" => true,
            "CHARGE_NOT_FOUND" => true,
            _ => false,
        };
    }

    /// <summary>Marks the hook Failed with a controlled error code (no PII / no free text).</summary>
    public void MarkFailed(string errorCode, DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.Pending)
            throw new DomainValidationException($"Only Pending hooks can be marked Failed (was {Status}).");
        if (string.IsNullOrWhiteSpace(errorCode))
            throw new DomainValidationException("LastErrorCode is required.");
        var code = errorCode.Trim();
        if (code.Length > LastErrorCodeMaxLength)
            throw new DomainValidationException(
                $"LastErrorCode must be at most {LastErrorCodeMaxLength} characters.");

        Status = SubscriptionInvoiceHookStatus.Failed;
        LastErrorCode = code;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }
}
