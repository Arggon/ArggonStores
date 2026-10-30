namespace ArggonStores.Application.Billing;

/// <summary>
/// Feature flag and gap clocks for seller subscriptions (#973). Default off = registration
/// and access behave as today.
/// Trial path (<c>PARAM_END_OF_TRIAL_POLICY</c>): GraceDays/SuspendDays/Retention = 7/14/90.
/// Paying PastDue (<c>PARAM_FAILED_PAYMENT_POLICY</c>, Option B / #1032): unshared clocks
/// GraceDays=10 (soft messaging), ReadOnlyFromDay=15, SuspendFromDay=30, Retention=90.
/// </summary>
public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    /// <summary>When false, skip trial create on register and do not gate on subscription.</summary>
    public bool SubscriptionsEnabled { get; set; }

    /// <summary>
    /// When false (default), hide baja/arrepentimiento entry points and return 404 from
    /// those POSTs. Stays off in production until #973 handles cancel and withdrawal end to
    /// end (#745 A / Legal). Independent of <see cref="SubscriptionsEnabled"/> so trials can
    /// ship without stub buttons.
    /// </summary>
    public bool SelfServiceCancelEnabled { get; set; }

    /// <summary>End-of-trial full-access window (UTC inclusive threshold). Trial only.</summary>
    public int GraceDays { get; set; } = 7;

    /// <summary>End-of-trial Suspended threshold (days from GraceStartedAt). Trial only.</summary>
    public int SuspendDays { get; set; } = 14;

    /// <summary>Operational retention after Suspend (trial path). Default 90.</summary>
    public int RetentionDaysAfterSuspend { get; set; } = 90;

    /// <summary>
    /// PastDue soft/MP-retry messaging window (Option B). Does <b>not</b> force ReadOnly;
    /// access stays full until <see cref="PastDueReadOnlyFromDay"/>.
    /// </summary>
    public int PastDueGraceDays { get; set; } = 10;

    /// <summary>PastDue → ReadOnly when now &gt;= GraceStartedAt + this many days (Option B = 15).</summary>
    public int PastDueReadOnlyFromDay { get; set; } = 15;

    /// <summary>PastDue → Suspended when now &gt;= GraceStartedAt + this many days (Option B = 30).</summary>
    public int PastDueSuspendFromDay { get; set; } = 30;

    /// <summary>PastDue retention days (Option B = 90). Gap job / purge later slices.</summary>
    public int PastDueRetentionDays { get; set; } = 90;
}
