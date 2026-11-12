using System.Net;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Infrastructure.Billing.Receptor.Arca;
using ArggonStores.Shared.Billing;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Billing.Receptor;

/// <summary>
/// #1266: <see cref="ArcaReceptorConditionSource"/> seam semantics — official-ID mapping, AC-23
/// unmapped drop, fresh cache, last-good cache with <c>Source="cache"</c> after a failed call, and
/// <c>Unavailable</c> (catalog → 503) when there is no answer and no cache. Hermetic: the real
/// FEParam client runs against a fake HTTP handler.
/// </summary>
public class ArcaReceptorConditionSourceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 12, 15, 0, 0, TimeSpan.Zero);

    private static readonly (int Id, string Description)[] OfficialRows =
    [
        (1, "IVA Responsable Inscripto"),
        (4, "IVA Sujeto Exento"),
        (5, "Consumidor Final"),
        (6, "Responsable Monotributo"),
        (7, "Sujeto No Categorizado"),
        (8, "Proveedor del Exterior"),
    ];

    private static (ArcaReceptorConditionSource Source, FakeArcaHttpHandler Handler, FakeTimeProvider Time, TestOptionsMonitor<ArcaReceptorOptions> Options)
        NewSource(
            Func<FakeArcaRequest, HttpResponseMessage> respond,
            Action<ArcaReceptorOptions>? configure = null,
            ILogger<ArcaReceptorConditionSource>? logger = null)
    {
        var options = ArcaTestOptions.Valid(configure);
        var monitor = new TestOptionsMonitor<ArcaReceptorOptions>(options);
        var time = new FakeTimeProvider(T0);
        var handler = new FakeArcaHttpHandler(respond);
        var client = new ArcaFeParamClient(
            new ArcaSoapHttpClient(new HttpClient(handler)),
            new FakeArcaTicketProvider(),
            monitor,
            NullLogger<ArcaFeParamClient>.Instance);
        var source = new ArcaReceptorConditionSource(
            client,
            monitor,
            time,
            logger ?? NullLogger<ArcaReceptorConditionSource>.Instance);
        return (source, handler, time, monitor);
    }

    [Fact]
    public async Task SuccessfulCall_MapsOfficialIds_DropsUnmappedRows_AC23()
    {
        var (source, handler, _, _) = NewSource(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse(OfficialRows)));

        var result = await source.GetConditionsAsync();

        Assert.True(result.Available);
        Assert.Equal("arca", result.Source);
        Assert.Equal(1, handler.Calls);
        Assert.Equal(
            [
                (ReceptorDocRules.ResponsableInscripto, 1),
                (ReceptorDocRules.Exento, 4),
                (ReceptorDocRules.ConsumidorFinal, 5),
                (ReceptorDocRules.Monotributo, 6),
            ],
            result.Entries.Select(e => (e.Key, e.CondicionIvaReceptorId)).ToArray());
        Assert.DoesNotContain(result.Entries, e => e.CondicionIvaReceptorId is 7 or 8);
    }

    [Fact]
    public async Task RowsWithAnotherCmpClase_AreDropped()
    {
        var (source, _, _, _) = NewSource(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponseWithClass(
        [
            (1, "IVA Responsable Inscripto", "A"),
            (4, "IVA Sujeto Exento", "A/M/C"), // combined classes: C appears as one token
            (5, "Consumidor Final", "C"),
            (6, "Responsable Monotributo", null), // absent class: accepted (we asked for C)
        ])));

        var result = await source.GetConditionsAsync();

        Assert.True(result.Available);
        Assert.Equal([4, 5, 6], result.Entries.Select(e => e.CondicionIvaReceptorId).ToArray());
    }

    [Fact]
    public async Task ConcurrentCalls_SingleFlight_OneHttpCall()
    {
        var (source, handler, _, _) = NewSource(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse(OfficialRows)));

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => source.GetConditionsAsync()));

        Assert.All(results, result => Assert.True(result.Available));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task SecondCallWithinTtl_IsServedFromCache_NoSecondHttpCall()
    {
        var (source, handler, _, _) = NewSource(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse(OfficialRows)));

        var first = await source.GetConditionsAsync();
        var second = await source.GetConditionsAsync();

        Assert.Equal("arca", second.Source);
        Assert.Equal(1, handler.Calls);
        Assert.Equal(first.Entries, second.Entries);
    }

    [Fact]
    public async Task FailedRefresh_ServesLastGoodAnswer_WithCacheSource()
    {
        var calls = 0;
        var (source, handler, time, _) = NewSource(_ =>
        {
            calls++;
            return calls == 1
                ? FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse(OfficialRows))
                : FakeArcaHttpHandler.Soap("boom", HttpStatusCode.InternalServerError);
        });

        var first = await source.GetConditionsAsync();
        time.Advance(TimeSpan.FromHours(2)); // TTL (1 h) expired → refresh is attempted and fails

        var second = await source.GetConditionsAsync();

        Assert.True(second.Available);
        Assert.Equal("cache", second.Source);
        Assert.Equal(first.Entries, second.Entries);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task FailureWithNoCache_ReturnsUnavailable_CatalogThenFailsClosed()
    {
        var (source, _, _, _) = NewSource(_ => FakeArcaHttpHandler.Soap("down", HttpStatusCode.ServiceUnavailable));

        var result = await source.GetConditionsAsync();

        Assert.False(result.Available);
        Assert.Equal("none", result.Source);
        Assert.Empty(result.Entries);
        Assert.Same(ReceptorConditionSourceResult.Unavailable, result);
    }

    [Fact]
    public async Task EmptyMappedAnswer_IsNotCachedAsSuccess_AndServesPreviousGoodAnswer()
    {
        var calls = 0;
        var (source, _, time, _) = NewSource(_ =>
        {
            calls++;
            return calls == 1
                ? FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse(OfficialRows))
                : FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse([(7, "Sujeto No Categorizado")]));
        });

        var first = await source.GetConditionsAsync();
        time.Advance(TimeSpan.FromHours(2));

        var second = await source.GetConditionsAsync();

        Assert.True(second.Available);
        Assert.Equal("cache", second.Source);
        Assert.Equal(first.Entries, second.Entries);
    }

    [Fact]
    public async Task FirstCallWithOnlyUnmappedRows_ReturnsUnavailable()
    {
        var (source, _, _, _) = NewSource(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.FeParamResponse([(7, "Sujeto No Categorizado"), (8, "Proveedor del Exterior")])));

        var result = await source.GetConditionsAsync();

        Assert.False(result.Available);
        Assert.Empty(result.Entries);
    }

    [Fact]
    public async Task StaleBeyondRetention_ReturnsUnavailable()
    {
        var calls = 0;
        // Prime a cache with a successful answer, then let it exceed both TTL and retention.
        var (source, _, time, _) = NewSource(_ =>
        {
            calls++;
            return calls == 1
                ? FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse(OfficialRows))
                : FakeArcaHttpHandler.Soap("down", HttpStatusCode.InternalServerError);
        },
            options => options.StaleRetentionSeconds = 3600);

        Assert.True((await source.GetConditionsAsync()).Available);
        time.Advance(TimeSpan.FromHours(3));

        var result = await source.GetConditionsAsync();

        Assert.False(result.Available);
        Assert.Empty(result.Entries);
    }

    [Fact]
    public async Task MalformedResponse_FailsClosed_NoExceptionLeaks()
    {
        var (source, _, _, _) = NewSource(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.Malformed));

        var result = await source.GetConditionsAsync();

        Assert.False(result.Available);
        Assert.Empty(result.Entries);
    }

    [Fact]
    public async Task FailureBackoff_PreventsHammeringArca()
    {
        var (source, handler, time, _) = NewSource(
            _ => FakeArcaHttpHandler.Soap("down", HttpStatusCode.BadGateway),
            options => options.FailureBackoffSeconds = 30);

        Assert.False((await source.GetConditionsAsync()).Available);
        Assert.Equal(1, handler.Calls);

        // Immediate retry stays inside the backoff window: no second call.
        Assert.False((await source.GetConditionsAsync()).Available);
        Assert.Equal(1, handler.Calls);

        // After the window a new attempt is allowed.
        time.Advance(TimeSpan.FromSeconds(31));
        Assert.False((await source.GetConditionsAsync()).Available);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public void MapRows_UsesOverrideTable_WhenConfigured()
    {
        var options = ArcaTestOptions.Valid(o => o.ConditionMap =
        [
            new ArcaConditionMapEntry { ArcaId = 20, Key = ReceptorDocRules.ConsumidorFinal, Description = "contador table" },
        ]);
        var rows = new List<ArcaCondicionIvaReceptorRow>
        {
            new(5, "Consumidor Final", "C"), // default table suppressed by the override
            new(20, "Consumidor Final (contador)", "C"),
            new(1, "IVA Responsable Inscripto", "C"),
        };

        var entries = ArcaReceptorConditionSource.MapRows(rows, options, logger: null);

        var entry = Assert.Single(entries);
        Assert.Equal(ReceptorDocRules.ConsumidorFinal, entry.Key);
        Assert.Equal(20, entry.CondicionIvaReceptorId);
    }

    [Fact]
    public async Task DuplicateMappedRow_KeepsFirst()
    {
        var (source, _, _, _) = NewSource(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse(
        [
            (5, "Consumidor Final"),
            (5, "Consumidor Final (duplicado)"),
        ])));

        var result = await source.GetConditionsAsync();

        var entry = Assert.Single(result.Entries);
        Assert.Equal(5, entry.CondicionIvaReceptorId);
        Assert.Equal("Consumidor Final", entry.Label);
    }

    [Fact]
    public async Task NeverFabricatesIds_MissingRowsMeansUnavailable()
    {
        var (source, _, _, _) = NewSource(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse([])));

        var result = await source.GetConditionsAsync();

        Assert.False(result.Available);
        Assert.Empty(result.Entries);
    }

    [Fact]
    public async Task FailuresAndLogs_NeverLeakCredentialsOrCertificatePassword()
    {
        var logger = new CapturingLogger<ArcaReceptorConditionSource>();
        var (source, _, _, _) = NewSource(
            _ => FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamError(
                "10246",
                "token=SOURCE-TOKEN-SECRET sign=SOURCE-SIGN-SECRET")),
            logger: logger);

        var result = await source.GetConditionsAsync();

        Assert.False(result.Available);
        Assert.NotEmpty(logger.Entries);
        Assert.All(logger.Entries, entry =>
        {
            Assert.DoesNotContain("SOURCE-TOKEN-SECRET", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("SOURCE-SIGN-SECRET", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(ArcaTestCertificate.Password, entry.Message, StringComparison.Ordinal);
            if (entry.Exception is not null)
            {
                Assert.DoesNotContain("SOURCE-TOKEN-SECRET", entry.Exception.Message, StringComparison.Ordinal);
                Assert.DoesNotContain("SOURCE-SIGN-SECRET", entry.Exception.Message, StringComparison.Ordinal);
            }
        });
    }
}
