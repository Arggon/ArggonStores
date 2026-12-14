using ArggonStores.Shared.Reports;

namespace ArggonStores.Web.Tests.Services;

public class ReportServiceTest
{
    private readonly Mock<IApiClient> _api = new();
    private readonly ReportService _sut;

    public ReportServiceTest() => _sut = new ReportService(_api.Object);

    private void Fails(Exception error)
        => _api.Setup(a => a.GetAsync<StoreReportResponse>(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(error);

    private static void AssertError(QueryResult<StoreReportResponse> result, string message)
    {
        Assert.True(result.IsError);
        Assert.False(result.IsLoading);
        Assert.Equal(message, result.Error);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task GetAsync_ReturnsTheReport()
    {
        var report = new StoreReportResponse();
        _api.Setup(a => a.GetAsync<StoreReportResponse>("/api/reports?from=2026-10-14&to=2026-10-15", It.IsAny<CancellationToken>())).ReturnsAsync(report);

        var result = await _sut.GetAsync(new DateOnly(2026, 10, 14), new DateOnly(2026, 10, 15));

        Assert.False(result.IsLoading);
        Assert.False(result.IsError);
        Assert.Null(result.Error);
        Assert.Same(report, result.Data);
    }

    [Fact]
    public async Task GetAsync_400WithProblemDetail_ReturnsTheDetail()
    {
        Fails(new ApiException(400, "{\"title\":\"Bad Request\",\"detail\":\"La fecha hasta no puede ser anterior a la desde.\"}", null));

        var result = await _sut.GetAsync(null, null);

        AssertError(result, "La fecha hasta no puede ser anterior a la desde.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{\"title\":\"Bad Request\"}")]
    public async Task GetAsync_400WithoutDetail_ReturnsRangeMessage(string? body)
    {
        Fails(new ApiException(400, body, "Bad Request"));

        var result = await _sut.GetAsync(null, null);

        AssertError(result, "Revisá el rango de fechas.");
    }

    [Fact]
    public async Task GetAsync_OtherFailure_ReturnsRetryMessage()
    {
        Fails(new HttpRequestException());

        var result = await _sut.GetAsync(null, null);

        AssertError(result, "Probá de nuevo en unos segundos.");
    }
}
