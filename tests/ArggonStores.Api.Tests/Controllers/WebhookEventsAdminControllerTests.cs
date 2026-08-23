using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class WebhookEventsAdminControllerTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;

    private HttpClient _managerClient = null!;
    private HttpClient _anonymousClient = null!;

    private static readonly Guid FailedEventId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid ProcessingEventId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid ProcessedEventId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");

    public WebhookEventsAdminControllerTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test_unused;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"WebhookEventsAdminTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _managerClient = _factory.CreateClient();
        _anonymousClient = _factory.CreateClient();

        _managerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager"));

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();

        await SeedTestDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _managerClient.Dispose();
        _anonymousClient.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task ListFailed_WithoutToken_Returns401()
    {
        var response = await _anonymousClient.GetAsync("/api/webhooks/events/failed");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Requeue_WithoutToken_Returns401()
    {
        var response = await _anonymousClient.PostAsync($"/api/webhooks/events/{FailedEventId}/requeue", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ListFailed_WithFailedEvent_ReturnsItemsWithoutRawPayload()
    {
        var response = await _managerClient.GetAsync("/api/webhooks/events/failed?take=50");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(content);
        var items = document.RootElement.EnumerateArray().ToList();

        var item = Assert.Single(items);
        Assert.Equal(FailedEventId, item.GetProperty("id").GetGuid());
        Assert.Equal("MercadoPago", item.GetProperty("provider").GetString());
        Assert.Equal("12345", item.GetProperty("providerReference").GetString());
        Assert.Equal(0, item.GetProperty("retryCount").GetInt32());
        Assert.Equal("Provider API unavailable.", item.GetProperty("lastError").GetString());
        Assert.False(item.TryGetProperty("rawPayload", out _));
        Assert.False(item.TryGetProperty("rawpayload", out _));
    }

    [Fact]
    public async Task Requeue_WithFailedEvent_Returns2xx_AndBecomesPendingWithNullNextRetryAt()
    {
        var response = await _managerClient.PostAsync($"/api/webhooks/events/{FailedEventId}/requeue", null);

        Assert.True(response.IsSuccessStatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var webhookEvent = await context.WebhookEvents.SingleAsync(we => we.Id == FailedEventId);

        Assert.Equal(WebhookEventStatus.Pending, webhookEvent.Status);
        Assert.Null(webhookEvent.NextRetryAt);
        Assert.Null(webhookEvent.LockedUntil);
    }

    [Fact]
    public async Task Requeue_WithNonFailedEvent_Returns409()
    {
        var processingResponse = await _managerClient.PostAsync(
            $"/api/webhooks/events/{ProcessingEventId}/requeue", null);
        Assert.Equal(HttpStatusCode.Conflict, processingResponse.StatusCode);

        var processedResponse = await _managerClient.PostAsync(
            $"/api/webhooks/events/{ProcessedEventId}/requeue", null);
        Assert.Equal(HttpStatusCode.Conflict, processedResponse.StatusCode);
    }

    [Fact]
    public async Task Requeue_WithUnknownId_Returns404()
    {
        var unknownId = Guid.NewGuid();

        var response = await _managerClient.PostAsync($"/api/webhooks/events/{unknownId}/requeue", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static string GenerateTestToken(string role)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var issuer = "ArggonStores";
        var audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", Guid.NewGuid().ToString()),
            new("Username", $"test{role.ToLower()}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLower()}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var failedEvent = new WebhookEvent(
            FailedEventId,
            "MercadoPago",
            "12345",
            "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"12345\"}}",
            DateTime.UtcNow);
        failedEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
        failedEvent.MarkFailed("Provider API unavailable.");
        await context.WebhookEvents.AddAsync(failedEvent);

        var processingEvent = new WebhookEvent(
            ProcessingEventId,
            "MercadoPago",
            "22222",
            "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"22222\"}}",
            DateTime.UtcNow);
        processingEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
        await context.WebhookEvents.AddAsync(processingEvent);

        var processedEvent = new WebhookEvent(
            ProcessedEventId,
            "MercadoPago",
            "33333",
            "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"33333\"}}",
            DateTime.UtcNow);
        processedEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
        processedEvent.MarkProcessed();
        await context.WebhookEvents.AddAsync(processedEvent);

        await context.SaveChangesAsync();
    }
}
