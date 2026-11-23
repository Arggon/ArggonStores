namespace ArggonStores.Domain.Webhooks;





public sealed class WebhookRequeueOptions
{
    public const string SectionName = "WebhookRequeue";






    public int MaxRequeuesPerEvent { get; set; } = 20;


    public TimeSpan Cooldown { get; set; } = TimeSpan.FromSeconds(30);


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
