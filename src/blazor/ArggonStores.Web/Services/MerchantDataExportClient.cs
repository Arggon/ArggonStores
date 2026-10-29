using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public interface IMerchantDataExportClient
{
    Task<(byte[] Bytes, string FileName, string ContentType)> DownloadAsync(string format, CancellationToken ct = default);
}

public sealed class MerchantDataExportClient(IApiClient api) : IMerchantDataExportClient
{
    public async Task<(byte[] Bytes, string FileName, string ContentType)> DownloadAsync(string format, CancellationToken ct = default)
    {
        var normalized = string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase) ? "csv" : "json";
        var bytes = await api.GetRawAsync($"/api/export/merchant?format={normalized}", ct);
        var fileName = normalized == "csv"
            ? "arggonstores-export.csv"
            : "arggonstores-export.json";
        var contentType = normalized == "csv" ? "text/csv" : "application/json";
        return (bytes, fileName, contentType);
    }
}
