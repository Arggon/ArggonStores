using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Store;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class RegisterRateLimitTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public RegisterRateLimitTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresTest_SuperSecret_Key_For_JWT_2026_256bit_Min",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["RateLimiting:Register:PermitLimit"] = "2",
                        ["RateLimiting:Register:WindowMinutes"] = "1",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"RegisterRateLimitTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static CreateStoreDto ValidRequest(string subdomain) => new()
    {
        Name = "Register Test Store",
        Address = "Test St 123",
        Subdomain = subdomain,
        Email = "store@example.com",
        Phone = "+54 11 5555-1234",
        OwnerUsername = $"owner_{subdomain}",
        OwnerPassword = "RegisterPass123!"
    };

    private async Task<(int Stores, int Users)> CountRowsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        return (await context.Stores.CountAsync(), await context.Users.CountAsync());
    }

    [Fact]
    public async Task Register_RateLimit_Returns429WithRetryAfter()
    {
        for (int i = 0; i < 3; i++)
        {
            var response = await _client.PostAsJsonAsync("/api/stores/register", ValidRequest($"ratelimitstore{i}"));

            if (i < 2)
            {
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            }
            else
            {
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
                Assert.True(response.Headers.Contains("Retry-After"), "429 response must include Retry-After header");

                var retryAfterValue = response.Headers.GetValues("Retry-After").First();
                Assert.True(int.TryParse(retryAfterValue, out var retryAfterSeconds),
                    $"Retry-After must be a positive integer, got '{retryAfterValue}'");
                Assert.InRange(retryAfterSeconds, 1, 60);

                var body = await response.Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
                Assert.NotNull(body);
                Assert.True(body!.ContainsKey("retryAfter"), "429 response must include retryAfter field");
                Assert.True(body["retryAfter"].ValueKind == JsonValueKind.Number, "retryAfter must be a number");
            }
        }
    }

    [Theory]
    [InlineData("BAD_SUB!")]
    [InlineData("-invalid")]
    [InlineData("in valid")]
    public async Task Register_InvalidSubdomain_Returns400AndNothingCreated(string invalidSubdomain)
    {
        var response = await _client.PostAsJsonAsync("/api/stores/register", ValidRequest(invalidSubdomain));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var (stores, users) = await CountRowsAsync();
        Assert.Equal(0, stores);
        Assert.Equal(0, users);
    }

    [Fact]
    public async Task Register_InvalidEmail_Returns400AndNothingCreated()
    {
        var request = ValidRequest("validstore");
        request.Email = "not-an-email";

        var response = await _client.PostAsJsonAsync("/api/stores/register", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var (stores, users) = await CountRowsAsync();
        Assert.Equal(0, stores);
        Assert.Equal(0, users);
    }

    [Fact]
    public async Task Register_InvalidPhone_Returns400AndNothingCreated()
    {
        var request = ValidRequest("validstore");
        request.Phone = "abc";

        var response = await _client.PostAsJsonAsync("/api/stores/register", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var (stores, users) = await CountRowsAsync();
        Assert.Equal(0, stores);
        Assert.Equal(0, users);
    }

    [Fact]
    public async Task Register_ValidRegistration_Returns201()
    {
        var response = await _client.PostAsJsonAsync("/api/stores/register", ValidRequest("validstore"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<RegisterStoreResponseDto>(JsonOptions);
        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result!.StoreId);
        Assert.NotEqual(Guid.Empty, result.UserId);

        var (stores, users) = await CountRowsAsync();
        Assert.Equal(1, stores);
        Assert.Equal(1, users);
    }
}
