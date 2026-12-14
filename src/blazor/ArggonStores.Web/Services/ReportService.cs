using System.Globalization;
using ArggonStores.Shared.Reports;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public interface IReportService
{
    Task<QueryResult<StoreReportResponse>> GetAsync(DateOnly? from, DateOnly? to, CancellationToken ct = default);
}

public class ReportService : IReportService
{
    private readonly IApiClient _api;

    public ReportService(IApiClient api) => _api = api;

    public async Task<QueryResult<StoreReportResponse>> GetAsync(DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        var q = new List<string>();
        if (from is { } f) q.Add("from=" + f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (to is { } t) q.Add("to=" + t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        try
        {
            var report = await _api.GetAsync<StoreReportResponse>("/api/reports" + (q.Count > 0 ? "?" + string.Join("&", q) : ""), ct);
            return QueryResult<StoreReportResponse>.FromCache(report);
        }
        catch (ApiException ex) when (ex.StatusCode == 400)
        {
            var detail = ex.TryGetProblemDetails(out var pd) ? pd?.Detail : null;
            return QueryResult<StoreReportResponse>.FromError(string.IsNullOrWhiteSpace(detail) ? "Revisá el rango de fechas." : detail);
        }
        catch (Exception)
        {
            return QueryResult<StoreReportResponse>.FromError("Probá de nuevo en unos segundos.");
        }
    }
}
