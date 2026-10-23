using ArggonStores.Api.HealthChecks;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Moq;

namespace ArggonStores.Tests.HealthChecks;

public class PaymentIndexesHealthCheckUnitTests
{
    // Security R2-P3-2: /health is anonymous; the failure description must be generic and
    // the detail must go to the log.
    [Fact]
    public async Task InspectionFailure_ReturnsGenericDegraded_AndLogsTheException()
    {
        var scopeFactory = new Mock<IServiceScopeFactory>();
        scopeFactory.Setup(f => f.CreateScope()).Throws(new InvalidOperationException("secret-host:5432 refused"));
        var logger = new CapturingLogger<PaymentIndexesHealthCheck>();
        var check = new PaymentIndexesHealthCheck(scopeFactory.Object, logger);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Equal("Payment indexes need attention; see the API logs", result.Description);
        Assert.DoesNotContain("secret-host", result.Description);
        Assert.DoesNotContain("IX_", result.Description);
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Exception is InvalidOperationException);
    }
}
