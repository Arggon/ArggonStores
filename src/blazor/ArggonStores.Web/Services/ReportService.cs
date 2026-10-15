using System.Globalization;
using ArggonStores.Shared.Reports;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public interface IReportService
{
    Task<StoreReportResponse> GetAsync(DateOnly? from, DateOnly? to, CancellationToken ct = default);
}

public class ReportService : IReportService
{
    private readonly IApiClient _api;

    public ReportService(IApiClient api) => _api = api;

    public Task<StoreReportResponse> GetAsync(DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        var q = new List<string>();
        if (from is { } f) q.Add("from=" + f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (to is { } t) q.Add("to=" + t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return _api.GetAsync<StoreReportResponse>("/api/reports" + (q.Count > 0 ? "?" + string.Join("&", q) : ""), ct);
    }
}
