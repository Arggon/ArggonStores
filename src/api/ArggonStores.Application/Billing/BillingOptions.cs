namespace ArggonStores.Application.Billing;

/// <summary>
/// Feature flag and gap clocks for seller subscriptions (#973). Default off = registration
/// and access behave as today.
/// </summary>
public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    /// <summary>When false, skip trial create on register and do not gate on subscription.</summary>
    public bool SubscriptionsEnabled { get; set; }

    /// <summary>End-of-trial / PastDue full-access window (UTC inclusive threshold).</summary>
    public int GraceDays { get; set; } = 7;

    public int SuspendDays { get; set; } = 14;

    public int RetentionDaysAfterSuspend { get; set; } = 90;
}
