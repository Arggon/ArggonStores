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

    /// <summary>
    /// #974 receptor re-queue marker: set the first (and only) time a
    /// <c>RECEIVER_CUIT_MISSING</c> hook is re-queued or flagged for manual review after the store
    /// saved a complete receptor profile. Never cleared, so the re-queue runs at most once per hook.
    /// </summary>
    public DateTime? ReceptorRequeuedAt { get; private set; }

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
        UpdatedAt = now + leaseDuration;
    }

    /// <summary>Marks the hook Issued with the fiscal document the outbox issued for it.</summary>
    public void MarkIssued(Guid fiscalDocumentId, DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.Pending)
            throw new DomainValidationException($"Only Pending hooks can be marked Issued (was {Status}).");
        if (fiscalDocumentId == Guid.Empty)
            throw new DomainValidationException("FiscalDocumentId is required.");

        Status = SubscriptionInvoiceHookStatus.Issued;
        FiscalDocumentId = fiscalDocumentId;
        LastErrorCode = null;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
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
