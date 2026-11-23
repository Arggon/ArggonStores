namespace ArggonStores.Application.Export;


public sealed class MerchantDataExportOptions
{
    public const string SectionName = "MerchantDataExport";


    public int MaxRowsPerSection { get; set; } = 50_000;


    public int CommandTimeoutSeconds { get; set; } = 180;


    public int MaxConcurrentExports { get; set; } = 2;


    public int ConcurrencyRetryAfterSeconds { get; set; } = 30;
}
