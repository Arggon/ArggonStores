namespace ArggonStores.Application.Retention;

/// <summary>
/// #1003b operational purge flags (design-1003 §6.7 / Security P2-1).
/// Config may only disable the job or force dry-run. It never arms real deletes —
/// that requires an unexpired, unconsumed <c>OperationalPurgeAuthorization</c> row.
/// </summary>
public sealed class RetentionOptions
{
    public const string SectionName = "Retention";

    /// <summary>Master switch for the hosted purge sweep. Default false until Gonzalo OK.</summary>
    public bool OperationalPurgeEnabled { get; set; }

    /// <summary>
    /// When true (default), run §6.1 gates + dry-run plan audit only — no archive writes,
    /// no state transitions, no ExecuteDelete.
    /// </summary>
    public bool OperationalPurgeDryRun { get; set; } = true;

    /// <summary>
    /// Years added to FiscalYearEnd for RetainUntil (Legal L6 / D5). Default 10.
    /// </summary>
    public int FiscalArchiveYears { get; set; } = 10;

    /// <summary>Days after SuspendedSince before purge is eligible. Default 90.</summary>
    public int OperationalPurgeDaysAfterSuspend { get; set; } = 90;

    /// <summary>ExecuteDelete batch size (1–5000). Default 1000.</summary>
    public int PurgeDeleteBatchSize { get; set; } = 1000;

    /// <summary>Platform sweep page size. Default 200.</summary>
    public int PurgeCandidateBatchSize { get; set; } = 200;
}
