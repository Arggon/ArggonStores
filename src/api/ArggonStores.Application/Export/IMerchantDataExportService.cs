using ArggonStores.Shared.Export;

namespace ArggonStores.Application.Export;

public enum MerchantDataExportFormat
{
    Json = 0,
    Csv = 1,
}

public sealed class MerchantDataExportDeniedException : Exception
{
    public MerchantDataExportDeniedException(string message) : base(message)
    {
    }
}

public sealed class MerchantDataExportResult
{
    public required byte[] Content { get; init; }
    public required string ContentType { get; init; }
    public required string FileName { get; init; }
    public required MerchantDataExportDocument Document { get; init; }
}

public interface IMerchantDataExportService
{
    /// <summary>
    /// Builds an export for <paramref name="storeId"/> only. Callers MUST pass the
    /// JWT tenant StoreId (never a client-supplied id). Throws
    /// <see cref="MerchantDataExportDeniedException"/> when CanExport is false.
    /// </summary>
    Task<MerchantDataExportResult> ExportAsync(
        Guid storeId,
        MerchantDataExportFormat format,
        CancellationToken cancellationToken = default);
}
