using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using ArggonStores.Api.HealthChecks;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ArggonStores.Tests.HealthChecks;

/// <summary>
/// #829 follow-up: QA measured /health/ready at ~24s against a hung DB. The DB-backed checks
/// must be bounded (~3s) including connection open. Runs without Docker: the "DB" is a local
/// TCP listener that accepts connections and never answers the Postgres startup.
/// </summary>
public sealed class HealthCheckTimeoutTests : IAsyncLifetime
{
    private readonly TcpListener _hungDb = new(IPAddress.Loopback, 0);
    private readonly List<TcpClient> _held = [];
    private readonly CancellationTokenSource _stop = new();
    private IntegrationTestFactory _factory = null!;

    public Task InitializeAsync()
    {
        _hungDb.Start();
        _ = Task.Run(async () =>
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    var client = await _hungDb.AcceptTcpClientAsync(_stop.Token);
                    lock (_held) { _held.Add(client); }
                }
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
            }
        });

        var port = ((IPEndPoint)_hungDb.LocalEndpoint).Port;
        // Driver timeouts are deliberately long, so only the health-check bound can end the wait.
        _factory = new IntegrationTestFactory(
            $"Host=127.0.0.1;Port={port};Database=hung;Username=u;Password=not-a-secret-829;Timeout=60;Command Timeout=60;Pooling=false");
        return Task.CompletedTask;
    }

    [Fact]
    public async Task HungDatabase_Ready_Returns503WithinFiveSeconds()
    {
        using var client = _factory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(30);

        var sw = Stopwatch.StartNew();
        var response = await client.GetAsync("/health/ready");
        sw.Stop();
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("\"PostgreSQL\":{\"status\":\"Unhealthy\"", body);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"/health/ready took {sw.Elapsed.TotalSeconds:0.0}s");
        Assert.True(sw.Elapsed >= TimeSpan.FromSeconds(2.5), $"bound fired too early: {sw.Elapsed.TotalSeconds:0.0}s");
        Assert.DoesNotContain("not-a-secret-829", body);
        Assert.DoesNotContain("timed out", body);
    }

    [Fact]
    public async Task DegradedMercadoPago_ReadyShowsGenericTextOnly()
    {
        const string detail = "MercadoPago is misconfigured for 1 store(s): Store 11111111-2222-3333-4444-555555555555: access token has a placeholder value.";
        using var factory = _factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.Configure<HealthCheckServiceOptions>(options =>
            {
                options.Registrations.Clear();
                options.Registrations.Add(new HealthCheckRegistration(
                    "mercado_pago", _ => new FixedCheck(HealthCheckResult.Degraded(detail)), null, null));
            })));
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"mercado_pago\":{\"status\":\"Degraded\",\"description\":\"Degraded; see the API logs\"", body);
        Assert.DoesNotContain("11111111", body);
        Assert.DoesNotContain("placeholder", body);
        Assert.DoesNotContain("misconfigured", body);
    }

    [Fact]
    public async Task RunAsync_OperationIgnoringCancellation_StillTimesOut()
    {
        var sw = Stopwatch.StartNew();

        await Assert.ThrowsAsync<TimeoutException>(() => HealthCheckTimeout.RunAsync(
            _ => new TaskCompletionSource<bool>().Task, TimeSpan.FromMilliseconds(200), CancellationToken.None));

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task RunAsync_CallerCancellation_IsNotReportedAsTimeout()
    {
        using var caller = new CancellationTokenSource();
        caller.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => HealthCheckTimeout.RunAsync(
            ct => Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => true, ct), TimeSpan.FromSeconds(5), caller.Token));
    }

    private sealed class FixedCheck(HealthCheckResult result) : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(result);
    }

    public async Task DisposeAsync()
    {
        _stop.Cancel();
        _hungDb.Stop();
        lock (_held) { _held.ForEach(c => c.Dispose()); }
        await _factory.DisposeAsync();
        _stop.Dispose();
    }
}
