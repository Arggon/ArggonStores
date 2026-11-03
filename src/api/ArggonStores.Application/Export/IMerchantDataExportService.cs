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

/// <summary>Process-wide export concurrency gate is full.</summary>
public sealed class MerchantDataExportBusyException : Exception
{
    public int RetryAfterSeconds { get; }

    public MerchantDataExportBusyException(int retryAfterSeconds)
        : base("Export busy: too many concurrent exports on this instance.")
    {
        RetryAfterSeconds = retryAfterSeconds;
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
        string actorOid,
        CancellationToken cancellationToken = default);
}
