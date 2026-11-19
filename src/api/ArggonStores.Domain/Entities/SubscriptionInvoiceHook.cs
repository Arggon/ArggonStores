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

    /// <summary>
    /// Audit / manual-review stamp for a <see cref="SubscriptionInvoiceHookStatus.NeedsReceptor"/>
    /// hook: set when a complete receptor save promotes it to Pending, when an audited ops
    /// re-date promotes it, or when it is flagged <c>OUTSIDE_CBTEFCH_WINDOW</c> and left
    /// not-claimable. Not a once-only guard — promotion is repeatable while the row is still
    /// NeedsReceptor and inside the window.
    /// </summary>
    public DateTime? ReceptorRequeuedAt { get; private set; }

    /// <summary>
    /// ART business date used instead of the <see cref="CreatedAt"/>-derived ART date as the
    /// <c>CbteFch</c> basis. <see langword="null"/> (the only value the worker/processor write)
    /// means "derive from CreatedAt". Set exclusively by the audited PlatformAdmin re-date
    /// resolution (<c>task-1266-needsreceptor-out-of-window-ops</c>), always inside the official
    /// window and never earlier than the ART date of <see cref="CreatedAt"/> (no backdating).
    /// The worker re-checks the window before claiming/issuing with it.
    /// </summary>
    public DateOnly? InvoiceDateOverride { get; private set; }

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
        var candidate = TruncateToMicroseconds(now + leaseDuration);
        // Never shorten a still-held (batch-sized) claim lease.
        if (candidate > UpdatedAt)
            UpdatedAt = candidate;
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

    /// <summary>
    /// Pending → NeedsReceptor: missing receptor data or a pre-CAE park (CbteFch window / WSFEv1
    /// 10016). No invoice row and no ARCA call. Not claimable.
    /// </summary>
    public void MarkNeedsReceptor(string errorCode, DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.Pending)
            throw new DomainValidationException($"Only Pending hooks can enter NeedsReceptor (was {Status}).");
        if (string.IsNullOrWhiteSpace(errorCode))
            throw new DomainValidationException("LastErrorCode is required.");
        var code = errorCode.Trim();
        if (code.Length > LastErrorCodeMaxLength)
            throw new DomainValidationException(
                $"LastErrorCode must be at most {LastErrorCodeMaxLength} characters.");

        Status = SubscriptionInvoiceHookStatus.NeedsReceptor;
        LastErrorCode = code;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }

    /// <summary>
    /// NeedsReceptor → Pending after a complete receptor save (or an in-window date resolve).
    /// <c>UpdatedAt = now</c> so the next sweep can claim the row. Production promotion uses a
    /// compare-and-swap UPDATE (Id + StoreId + Status=NeedsReceptor + CbteFch window).
    /// </summary>
    public void PromoteFromNeedsReceptor(DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.NeedsReceptor)
            throw new DomainValidationException($"Only NeedsReceptor hooks can be promoted to Pending (was {Status}).");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        Status = SubscriptionInvoiceHookStatus.Pending;
        LastErrorCode = null;
        ReceptorRequeuedAt = now;
        UpdatedAt = now;
    }

    /// <summary>
    /// Stays NeedsReceptor and stamps a manual-review code (typically <c>OUTSIDE_CBTEFCH_WINDOW</c>).
    /// </summary>
    public void FlagManualReview(string manualReviewCode, DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.NeedsReceptor)
            throw new DomainValidationException($"Only NeedsReceptor hooks can be flagged for manual review (was {Status}).");
        if (string.IsNullOrWhiteSpace(manualReviewCode))
            throw new DomainValidationException("LastErrorCode is required.");
        var code = manualReviewCode.Trim();
        if (code.Length > LastErrorCodeMaxLength)
            throw new DomainValidationException(
                $"LastErrorCode must be at most {LastErrorCodeMaxLength} characters.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        LastErrorCode = code;
        ReceptorRequeuedAt = now;
        UpdatedAt = now;
    }

    /// <summary>
    /// NeedsReceptor → Pending through the audited ops re-date resolution
    /// (<c>task-1266-needsreceptor-out-of-window-ops</c>): remembers the ops-chosen ART business
    /// date as the <c>CbteFch</c> basis so the flag-gated worker can issue inside the official
    /// window. Pure state transition — the caller validates window membership, the
    /// no-backdating rule and the non-data park code, persists the CAS and writes the audit row.
    /// </summary>
    public void RequeueWithInvoiceDate(DateOnly invoiceDate, DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.NeedsReceptor)
            throw new DomainValidationException(
                $"Only NeedsReceptor hooks can be re-dated to Pending (was {Status}).");
        if (invoiceDate == default)
            throw new DomainValidationException("InvoiceDate is required.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        Status = SubscriptionInvoiceHookStatus.Pending;
        LastErrorCode = null;
        InvoiceDateOverride = invoiceDate;
        ReceptorRequeuedAt = now;
        UpdatedAt = now;
    }

    /// <summary>
    /// NeedsReceptor → NotInvoiceable: the audited ops close path
    /// (<c>task-1266-needsreceptor-out-of-window-ops</c>) records that no fiscal document was or
    /// will be issued for this hook. Terminal: the claim query only selects Pending rows, so a
    /// closed hook can never be issued. The human reason lives in the insert-only
    /// <c>PlatformAudits</c> row written in the same transaction; <see cref="LastErrorCode"/>
    /// keeps the original park code for traceability.
    /// </summary>
    public void CloseAsNotInvoiceable(DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.NeedsReceptor)
            throw new DomainValidationException(
                $"Only NeedsReceptor hooks can be closed as NotInvoiceable (was {Status}).");

        Status = SubscriptionInvoiceHookStatus.NotInvoiceable;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }

    // Binding state machine (#1266 Architect review 5837222419): no runtime Failed→NeedsReceptor
    // or Failed→Pending. Failed→Issued remains the reconcile-adoption path. Legacy
    // Failed+RECEIVER_CUIT_MISSING rows are moved to NeedsReceptor only by the one-shot
    // 20261110013000_BackfillLegacyReceiverCuitMissingHooks1259 migration (StoreId+Id scoped,
    // audited, idempotent). The ISSUER_NOT_CONFIGURED / CHARGE_NOT_FOUND RequeueFromFailed hatch
    // was removed: no caller or invoice-hook runbook used it, and Failed→Pending is not in the
    // allowed table.
    //
    // #1266 ops resolution (task-1266-needsreceptor-out-of-window-ops) adds exactly two
    // audited PlatformAdmin transitions, both CAS (Id + StoreId + Status=NeedsReceptor) and both
    // restricted to non-data park codes (RECEIVER_CUIT_MISSING stays a store-fixable park):
    //   NeedsReceptor -> Pending          RequeueWithInvoiceDate (within-window re-date; worker
    //                                     re-checks the window and issues only when the
    //                                     PlatformInvoicing flag is ON)
    //   NeedsReceptor -> NotInvoiceable   CloseAsNotInvoiceable (terminal write-off, reason in
    //                                     PlatformAudits; no CAE input, no invoice row touched)
    // No other status can enter or leave NotInvoiceable, and no transition rewrites fiscal
    // snapshot columns (PlatformSubscriptionInvoices is never updated or NULLed here).
}
