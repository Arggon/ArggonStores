namespace ArggonStores.Application.Export;

/// <summary>Tunables for merchant data export (Terms / DPA A.8).</summary>
public sealed class MerchantDataExportOptions
{
    public const string SectionName = "MerchantDataExport";

    /// <summary>Hard cap per section so a huge tenant cannot OOM the API.</summary>
    public int MaxRowsPerSection { get; set; } = 50_000;

    /// <summary>EF command timeout applied only for the export BuildAsync path.</summary>
    public int CommandTimeoutSeconds { get; set; } = 180;

    /// <summary>Max simultaneous exports per API process (all stores).</summary>
    public int MaxConcurrentExports { get; set; } = 2;

    /// <summary>Retry-After seconds when the concurrency gate is full.</summary>
    public int ConcurrencyRetryAfterSeconds { get; set; } = 30;
}
