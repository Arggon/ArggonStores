using System.Net;
using ArggonStores.Api.HealthChecks;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Moq;

namespace ArggonStores.Tests.HealthChecks;

/// <summary>
/// Issue #791: readiness must fail (503) when PostgreSQL is unreachable, liveness must not
/// depend on the DB, and no health response may carry exception or upstream text.
/// These run without Docker: the DB is a closed local port.
/// </summary>
public class HealthEndpointsHardeningTests : IDisposable
{
    // Nothing listens on port 1, so every connection attempt fails fast.
    private const string DeadDatabase = "Host=127.0.0.1;Port=1;Database=health_791;Username=u;Password=not-a-secret-791;Timeout=2";
    private const string MpErrorText = "MP upstream error: invalid_token APP_USR-791-leak";

    private readonly IntegrationTestFactory _factory = new(DeadDatabase);

    [Theory]
    [InlineData("/health/ready")]
    [InlineData("/health")]
    public async Task DatabaseDown_ReadinessAndHealth_Return503WithoutDetails(string path)
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("\"PostgreSQL\":{\"status\":\"Unhealthy\"", body);
        AssertNoLeak(body);
    }

    [Fact]
    public async Task DatabaseDown_Liveness_StaysUp()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("PostgreSQL", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task FailingMercadoPagoCheck_DoesNotLeakProviderTextInReady()
    {
        using var factory = _factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.Configure<HealthCheckServiceOptions>(options =>
            {
                var mp = options.Registrations.Single(r => r.Name == "mercado_pago");
                options.Registrations.Remove(mp);
                options.Registrations.Add(new HealthCheckRegistration(
                    "mercado_pago",
                    _ => new ThrowingCheck(),
                    failureStatus: null,
                    tags: null));
            })));
        using var client = factory.CreateClient();

        var body = await (await client.GetAsync("/health/ready")).Content.ReadAsStringAsync();

        Assert.Contains("\"mercado_pago\":{\"status\":\"Unhealthy\"", body);
        Assert.DoesNotContain("invalid_token", body);
        Assert.DoesNotContain("APP_USR", body);
        AssertNoLeak(body);
    }

    [Fact]
    public async Task MercadoPagoCheck_Exception_HasGenericDescriptionAndKeepsTheException()
    {
        var scopeFactory = new Mock<IServiceScopeFactory>();
        scopeFactory.Setup(f => f.CreateScope()).Throws(new InvalidOperationException(MpErrorText));
        var check = new MercadoPagoHealthCheck(scopeFactory.Object);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("MercadoPago health check failed", result.Description);
        Assert.IsType<InvalidOperationException>(result.Exception);
    }

    [Fact]
    public async Task PostgreSqlCheck_Exception_HasGenericDescription()
    {
        var scopeFactory = new Mock<IServiceScopeFactory>();
        scopeFactory.Setup(f => f.CreateScope()).Throws(new InvalidOperationException("Host=secret-db:5432 refused"));
        var check = new PostgreSqlHealthCheck(scopeFactory.Object);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("PostgreSQL is not reachable", result.Description);
        Assert.DoesNotContain("secret-db", result.Description);
    }

    private static void AssertNoLeak(string body)
    {
        Assert.DoesNotContain("Exception", body);
        Assert.DoesNotContain("127.0.0.1", body);
        Assert.DoesNotContain("not-a-secret-791", body);
        Assert.DoesNotContain("Password", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("MP upstream error", body);
        Assert.DoesNotContain("refused", body, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class ThrowingCheck : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(HealthCheckResult.Unhealthy(MpErrorText, new HttpRequestException(MpErrorText)));
    }

    public void Dispose() => _factory.Dispose();
}
