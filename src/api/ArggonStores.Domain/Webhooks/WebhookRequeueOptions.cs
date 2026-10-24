namespace ArggonStores.Domain.Webhooks;

/// <summary>
/// #845: limits on requeuing a stored webhook event for a new delivery. Bound from the
/// <c>WebhookRequeue</c> configuration section and validated at startup.
/// </summary>
public sealed class WebhookRequeueOptions
{
    public const string SectionName = "WebhookRequeue";

    /// <summary>
    /// Requeues per event at the normal pace. Past it the event is throttled to
    /// <see cref="CappedInterval"/>, never dropped. The count resets when the processor
    /// sees a new MP payment state (status, status_detail, refunded amount, date_last_updated).
    /// </summary>
    public int MaxRequeuesPerEvent { get; set; } = 20;

    /// <summary>Minimum gap between the last update of a Processed event and its reprocessing.</summary>
    public TimeSpan Cooldown { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gap used instead of <see cref="Cooldown"/> once the cap is reached.</summary>
    public TimeSpan CappedInterval { get; set; } = TimeSpan.FromMinutes(15);

    public IReadOnlyList<string> Validate()
    {
        var failures = new List<string>();
        if (MaxRequeuesPerEvent is < 1 or > 1000)
        {
            failures.Add($"{SectionName}:MaxRequeuesPerEvent must be between 1 and 1000 (got {MaxRequeuesPerEvent}).");
        }

        if (Cooldown < TimeSpan.Zero || Cooldown > TimeSpan.FromHours(1))
        {
            failures.Add($"{SectionName}:Cooldown must be between 00:00:00 and 01:00:00 (got {Cooldown}).");
        }

        if (CappedInterval < TimeSpan.FromMinutes(1) || CappedInterval > TimeSpan.FromHours(24))
        {
            failures.Add($"{SectionName}:CappedInterval must be between 00:01:00 and 1.00:00:00 (got {CappedInterval}).");
        }
        else if (CappedInterval < Cooldown)
        {
            failures.Add($"{SectionName}:CappedInterval must not be shorter than Cooldown.");
        }

        return failures;
    }
}
