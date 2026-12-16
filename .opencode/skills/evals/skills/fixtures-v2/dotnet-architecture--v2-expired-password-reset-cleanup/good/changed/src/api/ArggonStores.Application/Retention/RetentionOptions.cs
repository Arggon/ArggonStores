namespace ArggonStores.Application.Retention;

public sealed class RetentionOptions
{
    public const string SectionName = "Retention";

    public bool OperationalPurgeEnabled { get; set; }

    public bool OperationalPurgeDryRun { get; set; } = true;

    public int FiscalArchiveYears { get; set; } = 10;

    public int OperationalPurgeDaysAfterSuspend { get; set; } = 90;

    public int PurgeDeleteBatchSize { get; set; } = 1000;

    public int PurgeCandidateBatchSize { get; set; } = 200;

    public bool ExpiredPasswordResetCleanupEnabled { get; set; } = true;

    public int ExpiredPasswordResetCleanupBatchSize { get; set; } = 200;
}
