using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Append-only subscription audit (#783 pattern). No mutators; DB trigger rejects UPDATE/DELETE.
/// </summary>
public sealed class StoreSubscriptionEvent : ITenantScoped
{
    private StoreSubscriptionEvent()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid StoreSubscriptionId { get; private set; }
    public SubscriptionStatus? FromStatus { get; private set; }
    public SubscriptionStatus ToStatus { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string? ProviderReference { get; private set; }
    public string? PayloadDigest { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public static class Reasons
    {
        public const string TrialStarted = "trial-started";
        public const string TrialEndedAwaiting = "trial-ended-awaiting";
        public const string EnteredPastDue = "entered-past-due";
        public const string AccessModeSet = "access-mode-set";
        public const string EnteredReadOnly = "entered-read-only";
        public const string EnteredSuspended = "entered-suspended";
        public const string RetentionStarted = "retention-started";
        public const string TrialReminder14d = "trial-reminder-14d";
        public const string TrialReminder7d = "trial-reminder-7d";
        public const string TrialReminder1d = "trial-reminder-1d";
        public const string PaymentApplied = "payment-applied";
        public const string PaymentAmountMismatch = "payment-amount-mismatch";
        public const string LatePaymentOnCancelled = "late-payment-on-cancelled";
        public const string RecoveredToActive = "recovered-to-active";
        public const string MpCancelled = "mp-cancelled";
        public const string VolumeSnapshotChanged = "volume-snapshot-changed";
        public const string BandNoticeSent = "band-notice";
        public const string BandApplied = "band-applied";
        public const string BandCancelled = "band-cancelled";
        public const string MpAmountUpdated = "mp-amount-update";
        public const string MpAmountReconciled = "mp-amount-reconciled";
        public const string MpAmountReconcileExhausted = "mp-amount-reconcile-exhausted";
        public const string BandB4Clamped = "band-b4-clamped";
        public const string BandEnterpriseThreshold = "band-enterprise-threshold";
        public const string ResubscribeStarted = "resubscribe-started";
        public const string MerchantBaja = "merchant-baja";
        public const string MerchantArrepentimiento = "merchant-arrepentimiento";
        /// <summary>
        /// #745 B2 overdue SLA alert — <b>not</b> a status transition. Writers must set
        /// <c>fromStatus == toStatus</c> to the subscription's current status (reminder-style).
        /// History readers should not treat this reason as Cancelled/entered-*.
        /// </summary>
        public const string ConstanciaOverdue72h = "constancia-overdue-72h";
    }

    public static StoreSubscriptionEvent Create(
        Guid storeId,
        Guid storeSubscriptionId,
        SubscriptionStatus? fromStatus,
        SubscriptionStatus toStatus,
        string reason,
        DateTime utcNow,
        string? providerReference = null,
        string? payloadDigest = null)
    {
        if (storeId == Guid.Empty || storeSubscriptionId == Guid.Empty)
            throw new DomainValidationException("StoreId and StoreSubscriptionId are required.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainValidationException("Reason is required.");

        return new StoreSubscriptionEvent
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            StoreSubscriptionId = storeSubscriptionId,
            FromStatus = fromStatus,
            ToStatus = toStatus,
            Reason = reason.Trim(),
            ProviderReference = providerReference,
            PayloadDigest = payloadDigest,
            CreatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
        };
    }
}
