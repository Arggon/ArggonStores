using System.Net;
using System.Text.Json;
using ArggonStores.Api.HealthChecks;
using ArggonStores.Api.Services;
using ArggonStores.Application.Orders;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArggonStores.Tests.Services;

public sealed class MercadoPagoReconcileAlertAcceptanceTests
    : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoReconcileAlertAcceptanceTests>>, IAsyncLifetime
{
    private const string HoldTheLease = "SELECT pg_advisory_lock(7481089);";
    private const string ReleaseTheLease = "SELECT pg_advisory_unlock(7481089);";
    private static readonly Guid StoreId = Guid.Parse("13000000-0000-0000-0000-000000000003");
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    private readonly PostgreSqlDatabaseFixture<MercadoPagoReconcileAlertAcceptanceTests> _fixture;

    public MercadoPagoReconcileAlertAcceptanceTests(
        PostgreSqlDatabaseFixture<MercadoPagoReconcileAlertAcceptanceTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await context.Database.ExecuteSqlRawAsync("""DELETE FROM "MercadoPagoReconcileStates";""");
        await ReconcileSeed.AddEnabledStoreAsync(context, StoreId);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task JobThatStopsFinishingSweeps_RaisesHeartbeatWithinTwoPeriods_AndClearsWhenTheyResume()
    {
        var (factory, clock) = CreateFactory(new ReconcilerThatEndsWell());
        await using (factory)
        {
            using var client = factory.CreateClient();

            clock.Advance(TimeSpan.FromSeconds(5));
            var firstOk = await PollAsync(client, body => IsVerdict(body, "ok") && HasLastOk(body));
            var firstOkAt = firstOk.Body.GetProperty("lastOkAtUtc").GetDateTime();

            await using var holder = new NpgsqlConnection(_fixture.ConnectionString);
            await holder.OpenAsync();
            await ExecAsync(holder, HoldTheLease);

            clock.Advance(firstOkAt.AddMinutes(2) - clock.GetUtcNow().UtcDateTime);
            var onTime = await ReadAsync(client);
            Assert.Equal(HttpStatusCode.OK, onTime.StatusCode);
            Assert.Equal("ok", onTime.Body.GetProperty("status").GetString());

            clock.Advance(TimeSpan.FromSeconds(1));
            var late = await ReadAsync(client);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, late.StatusCode);
            AssertAlerts(late.Body, "heartbeat");

            await ExecAsync(holder, ReleaseTheLease);

            var resumed = await PollAsync(
                client,
                body => IsVerdict(body, "ok") && body.GetProperty("lastOkAtUtc").GetDateTime() > firstOkAt,
                advanceWhileWaiting: clock);
            Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        }
    }

    [Fact]
    public async Task SweepThatFails_RaisesSweepFailure()
    {
        var (factory, clock) = CreateFactory(new ReconcilerThatFails());
        await using (factory)
        {
            using var client = factory.CreateClient();

            clock.Advance(TimeSpan.FromSeconds(5));

            var failed = await PollAsync(client, body => IsVerdict(body, "alert"));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
            AssertAlerts(failed.Body, "sweep_failure");
            Assert.Equal(clock.GetUtcNow().UtcDateTime, failed.Body.GetProperty("lastErrorAtUtc").GetDateTime());
        }
    }

    [Fact]
    public async Task SweepsThatMakeNoProgress_RaiseDriftAloneFromTheThird()
    {
        var (factory, clock) = CreateFactory(new ReconcilerThatFailsOnACandidate());
        await using (factory)
        {
            using var client = factory.CreateClient();

            clock.Advance(TimeSpan.FromSeconds(5));
            var first = await PollAsync(client, body => DriftSweeps(body) == 1);
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            AssertAlerts(first.Body);

            var second = await PollAsync(client, body => DriftSweeps(body) == 2, advanceWhileWaiting: clock);
            Assert.Equal(HttpStatusCode.OK, second.StatusCode);

            var third = await PollAsync(client, body => DriftSweeps(body) == 3, advanceWhileWaiting: clock);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, third.StatusCode);
            AssertAlerts(third.Body, "drift");
        }
    }

    private (WebApplicationFactory<Program> Factory, FakeTimeProvider Clock) CreateFactory(
        IMercadoPagoOrderReconciler reconciler)
    {
        var now = DateTime.UtcNow;
        var clock = new FakeTimeProvider(now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond)));
        var factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["Reconcile:Enabled"] = "true",
                ["Reconcile:PeriodMinutes"] = "1",
                ["Reconcile:InitialDelaySeconds"] = "0",
            },
            configureTestServices: services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.RemoveAll<ProcessStartTime>();
                services.AddSingleton(new ProcessStartTime(clock.GetUtcNow().UtcDateTime));
                services.RemoveAll<IMercadoPagoOrderReconciler>();
                services.AddScoped(_ => reconciler);
            });
        return (factory, clock);
    }

    private static async Task<Answer> PollAsync(
        HttpClient client,
        Func<JsonElement, bool> until,
        FakeTimeProvider? advanceWhileWaiting = null)
    {
        var limit = DateTime.UtcNow + Deadline;
        var nextAdvance = DateTime.UtcNow;
        Answer last;
        do
        {
            if (advanceWhileWaiting is not null && DateTime.UtcNow >= nextAdvance)
            {
                advanceWhileWaiting.Advance(TimeSpan.FromSeconds(10));
                nextAdvance = DateTime.UtcNow.AddMilliseconds(500);
            }

            last = await ReadAsync(client);
            if (until(last.Body))
            {
                return last;
            }

            await Task.Delay(50);
        }
        while (DateTime.UtcNow < limit);

        Assert.Fail($"The endpoint did not answer as expected within {Deadline}. Last answer: {last.Text}");
        return last;
    }

    private static async Task<Answer> ReadAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/health/reconcile");
        var text = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(text);
        return new Answer(response.StatusCode, json.RootElement.Clone(), text);
    }

    private static bool IsVerdict(JsonElement body, string verdict) =>
        body.GetProperty("status").GetString() == verdict;

    private static bool HasLastOk(JsonElement body) =>
        body.GetProperty("lastOkAtUtc").ValueKind == JsonValueKind.String;

    private static int DriftSweeps(JsonElement body) =>
        body.GetProperty("driftSweeps").GetInt32();

    private static void AssertAlerts(JsonElement body, params string[] expected) =>
        Assert.Equal(expected, body.GetProperty("alerts").EnumerateArray().Select(alert => alert.GetString()!).ToArray());

    private static async Task ExecAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private sealed record Answer(HttpStatusCode StatusCode, JsonElement Body, string Text);

    private sealed class ReconcilerThatEndsWell : IMercadoPagoOrderReconciler
    {
        public Task<MercadoPagoOrderReconcileStoreResult> ReconcileStoreAsync(
            Guid storeId,
            ReconcileOptions options,
            string correlationId,
            CancellationToken cancellationToken = default) => Task.FromResult(new MercadoPagoOrderReconcileStoreResult());
    }

    private sealed class ReconcilerThatFails : IMercadoPagoOrderReconciler
    {
        public Task<MercadoPagoOrderReconcileStoreResult> ReconcileStoreAsync(
            Guid storeId,
            ReconcileOptions options,
            string correlationId,
            CancellationToken cancellationToken = default) => throw new InvalidOperationException("mp down");
    }

    private sealed class ReconcilerThatFailsOnACandidate : IMercadoPagoOrderReconciler
    {
        public Task<MercadoPagoOrderReconcileStoreResult> ReconcileStoreAsync(
            Guid storeId,
            ReconcileOptions options,
            string correlationId,
            CancellationToken cancellationToken = default) => Task.FromResult(new MercadoPagoOrderReconcileStoreResult
            {
                OrdersScanned = 1,
                MpErrors = 1
            });
    }
}
