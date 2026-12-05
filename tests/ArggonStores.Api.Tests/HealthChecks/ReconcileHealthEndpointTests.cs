using System.Net;
using System.Text.Json;
using ArggonStores.Api.HealthChecks;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.HealthChecks;

public sealed class ReconcileHealthEndpointTests
    : IClassFixture<PostgreSqlDatabaseFixture<ReconcileHealthEndpointTests>>, IAsyncLifetime
{
    private const string DeadDatabase = "Host=127.0.0.1;Port=1;Database=health_130;Username=u;Password=not-a-secret-130;Timeout=2";

    private static readonly DateTime Now = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlDatabaseFixture<ReconcileHealthEndpointTests> _fixture;

    public ReconcileHealthEndpointTests(PostgreSqlDatabaseFixture<ReconcileHealthEndpointTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await context.Database.ExecuteSqlRawAsync("""DELETE FROM "MercadoPagoReconcileStates";""");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task JobOff_WithoutAlerts_Answers200Disabled()
    {
        using var factory = CreateFactory(enabled: false);

        var body = await ReadAsync(factory, HttpStatusCode.OK, "disabled");

        AssertAlerts(body);
        Assert.Equal(15, body.GetProperty("periodMinutes").GetInt32());
        Assert.Equal(30, body.GetProperty("windowMinutes").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("lastOkAtUtc").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("lastErrorAtUtc").ValueKind);
        Assert.Equal(0, body.GetProperty("driftSweeps").GetInt32());
    }

    [Fact]
    public async Task JobOn_WithASweepThatEndedInsideTheWindow_Answers200Ok()
    {
        var store = CreateStore();
        await store.RecordOkAsync(Now.AddMinutes(-10), madeNoProgress: false, CancellationToken.None);
        using var factory = CreateFactory(enabled: true, periodMinutes: 7);

        var body = await ReadAsync(factory, HttpStatusCode.OK, "ok");

        AssertAlerts(body);
        Assert.Equal(7, body.GetProperty("periodMinutes").GetInt32());
        Assert.Equal(14, body.GetProperty("windowMinutes").GetInt32());
        Assert.Equal(Now.AddMinutes(-10), body.GetProperty("lastOkAtUtc").GetDateTime());
    }

    [Fact]
    public async Task SweepFailure_Answers503AndNamesItself()
    {
        var store = CreateStore();
        await store.RecordOkAsync(Now.AddMinutes(-10), madeNoProgress: false, CancellationToken.None);
        await store.RecordErrorAsync(Now.AddMinutes(-5), CancellationToken.None);
        using var factory = CreateFactory(enabled: true);

        var body = await ReadAsync(factory, HttpStatusCode.ServiceUnavailable, "alert");

        AssertAlerts(body, "sweep_failure");
        Assert.Equal(Now.AddMinutes(-5), body.GetProperty("lastErrorAtUtc").GetDateTime());
    }

    [Fact]
    public async Task Heartbeat_Answers503AndNamesItself()
    {
        var store = CreateStore();
        await store.RecordOkAsync(Now.AddMinutes(-31), madeNoProgress: false, CancellationToken.None);
        using var factory = CreateFactory(enabled: true);

        var body = await ReadAsync(factory, HttpStatusCode.ServiceUnavailable, "alert");

        AssertAlerts(body, "heartbeat");
    }

    [Fact]
    public async Task Drift_Answers503AndNamesItself()
    {
        var store = CreateStore();
        for (var sweep = 0; sweep < 3; sweep++)
        {
            await store.RecordOkAsync(Now.AddMinutes(-10), madeNoProgress: true, CancellationToken.None);
        }

        using var factory = CreateFactory(enabled: true);

        var body = await ReadAsync(factory, HttpStatusCode.ServiceUnavailable, "alert");

        AssertAlerts(body, "drift");
        Assert.Equal(3, body.GetProperty("driftSweeps").GetInt32());
    }

    [Fact]
    public async Task DoubleCharge_Answers503AndNamesItself_WhileTheJobIsOff()
    {
        await using (var context = _fixture.CreateContext())
        {
            await ReconcileSeed.AddAttentionAsync(
                context, OrderAttentionEvent.Raised, OrderAttentionReason.DoubleCharge, Now.AddMinutes(-5));
        }

        using var factory = CreateFactory(enabled: false);

        var body = await ReadAsync(factory, HttpStatusCode.ServiceUnavailable, "alert");

        AssertAlerts(body, "double_charge");
    }

    [Theory]
    [InlineData(false, HttpStatusCode.OK)]
    [InlineData(true, HttpStatusCode.ServiceUnavailable)]
    public async Task Head_AnswersTheStatusOfGet_WithAnEmptyBody(bool drift, HttpStatusCode expected)
    {
        var store = CreateStore();
        for (var sweep = 0; sweep < (drift ? 3 : 1); sweep++)
        {
            await store.RecordOkAsync(Now.AddMinutes(-10), madeNoProgress: drift, CancellationToken.None);
        }

        using var factory = CreateFactory(enabled: true);
        using var client = factory.CreateClient();
        using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/health/reconcile"));
        using var get = await client.GetAsync("/health/reconcile");

        Assert.Equal(expected, head.StatusCode);
        Assert.Equal(get.StatusCode, head.StatusCode);
        Assert.Equal(string.Empty, await head.Content.ReadAsStringAsync());
        Assert.NotEqual(string.Empty, await get.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Post_Answers405()
    {
        using var factory = CreateFactory(enabled: true);
        using var client = factory.CreateClient();

        using var response = await client.PostAsync("/health/reconcile", null);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task UnreachableDatabase_Answers503ErrorWithoutTheException()
    {
        using var factory = new IntegrationTestFactory(DeadDatabase);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/reconcile");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("\"status\":\"error\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", text);
        Assert.DoesNotContain("127.0.0.1", text);
        Assert.DoesNotContain("not-a-secret-130", text);
        Assert.DoesNotContain("Password", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refused", text, StringComparison.OrdinalIgnoreCase);
    }

    private WebApplicationFactory<Program> CreateFactory(bool enabled, int periodMinutes = 15) =>
        new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["Reconcile:Enabled"] = enabled ? "true" : "false",
                ["Reconcile:PeriodMinutes"] = periodMinutes.ToString(),
            },
            configureTestServices: services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
                services.RemoveAll<ProcessStartTime>();
                services.AddSingleton(new ProcessStartTime(Now.AddHours(-1)));
            });

    private static async Task<JsonElement> ReadAsync(
        WebApplicationFactory<Program> factory,
        HttpStatusCode expectedStatus,
        string expectedVerdict)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health/reconcile");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.StartsWith("{\"status\":", text, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(text);
        var body = json.RootElement;
        Assert.Equal(expectedVerdict, body.GetProperty("status").GetString());
        return body.Clone();
    }

    private static void AssertAlerts(JsonElement body, params string[] expected) =>
        Assert.Equal(expected, body.GetProperty("alerts").EnumerateArray().Select(alert => alert.GetString()!).ToArray());

    private MercadoPagoReconcileStateStore CreateStore() => new(_fixture.CreateContext());
}
