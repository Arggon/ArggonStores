using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace Clean.E2E.Tests;

public class StackSmokeTests
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri(Environment.GetEnvironmentVariable("CLEAN_E2E_BASE_URL") ?? "http://localhost:8080")
    };

    [Fact]
    public async Task Real_stack_is_ready_and_round_trips_an_order()
    {
        var ready = await Http.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);

        var create = await Http.PostAsJsonAsync(
            "/api/v1/orders",
            new { customerName = "Ada", lines = new[] { new { quantity = 1, unitPrice = 9.5m } } });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
    }
}
