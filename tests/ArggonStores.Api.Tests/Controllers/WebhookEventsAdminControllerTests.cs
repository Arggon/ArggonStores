using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class WebhookEventsAdminControllerTests : IClassFixture<PostgreSqlDatabaseFixture<WebhookEventsAdminControllerTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<WebhookEventsAdminControllerTests> _fixture;
    private readonly IntegrationTestFactory _factory;

    private HttpClient _managerClient = null!;
    private HttpClient _anonymousClient = null!;
    private HttpClient _managerBClient = null!;
    private HttpClient _managerNoStoreClient = null!;

    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-0730-0000-0000-00000000000a");
    private static readonly Guid StoreBId = Guid.Parse("bbbbbbbb-0730-0000-0000-00000000000b");
    private static readonly Guid StoreBFailedEventId = Guid.Parse("bbbbbbbb-0730-0000-0000-0000000000e1");
    private static readonly Guid StorelessFailedEventId = Guid.Parse("cccccccc-0730-0000-0000-0000000000e2");

    private static readonly Guid FailedEventId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid ProcessingEventId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid ProcessedEventId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");

    public WebhookEventsAdminControllerTests(PostgreSqlDatabaseFixture<WebhookEventsAdminControllerTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _managerClient = _factory.CreateClient();
        _managerClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        _anonymousClient = _factory.CreateClient();
        _anonymousClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        _managerBClient = _factory.CreateClient();
        _managerBClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        _managerNoStoreClient = _factory.CreateClient();
        _managerNoStoreClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        _managerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", StoreAId));
        _managerBClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", StoreBId));
        _managerNoStoreClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", null));

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();
    }

    public async Task DisposeAsync()
    {
        _managerClient.Dispose();
        _anonymousClient.Dispose();
        _managerBClient.Dispose();
        _managerNoStoreClient.Dispose();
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
        var context = scope.ServiceProvider.GetRequiredService<ArggonStores.Infrastructure.Data.PosDbContext>();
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

    [Fact]
    public async Task ListFailed_TwoStores_EachManagerSeesOnlyOwnStoreEvents_AndStorelessIsHidden()
    {
        var idsA = await GetFailedIdsAsync(_managerClient);
        var idsB = await GetFailedIdsAsync(_managerBClient);

        Assert.Equal([FailedEventId], idsA);
        Assert.Equal([StoreBFailedEventId], idsB);
        Assert.DoesNotContain(StorelessFailedEventId, idsA);
        Assert.DoesNotContain(StorelessFailedEventId, idsB);
    }

    [Fact]
    public async Task Requeue_OtherStoresEvent_Returns404_AndLeavesEventUntouched()
    {
        var response = await _managerBClient.PostAsync($"/api/webhooks/events/{FailedEventId}/requeue", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ArggonStores.Infrastructure.Data.PosDbContext>();
        var webhookEvent = await context.WebhookEvents.SingleAsync(we => we.Id == FailedEventId);
        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        Assert.Equal("Provider API unavailable.", webhookEvent.LastError);
    }

    [Fact]
    public async Task Requeue_StorelessEvent_Returns404ForStoreManagers()
    {
        var responseA = await _managerClient.PostAsync($"/api/webhooks/events/{StorelessFailedEventId}/requeue", null);
        var responseB = await _managerBClient.PostAsync($"/api/webhooks/events/{StorelessFailedEventId}/requeue", null);

        Assert.Equal(HttpStatusCode.NotFound, responseA.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, responseB.StatusCode);
    }

    [Fact]
    public async Task Requeue_OwnStoreEvent_KeepsLastErrorHistory()
    {
        var response = await _managerClient.PostAsync($"/api/webhooks/events/{FailedEventId}/requeue", null);
        Assert.True(response.IsSuccessStatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ArggonStores.Infrastructure.Data.PosDbContext>();
        var webhookEvent = await context.WebhookEvents.SingleAsync(we => we.Id == FailedEventId);
        Assert.Equal(WebhookEventStatus.Pending, webhookEvent.Status);
        Assert.Equal("Provider API unavailable.", webhookEvent.LastError);
    }

    [Fact]
    public async Task Endpoints_ManagerWithoutStoreClaim_Return403()
    {
        var list = await _managerNoStoreClient.GetAsync("/api/webhooks/events/failed");
        var requeue = await _managerNoStoreClient.PostAsync($"/api/webhooks/events/{StorelessFailedEventId}/requeue", null);

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, requeue.StatusCode);
    }

    private static async Task<List<Guid>> GetFailedIdsAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/webhooks/events/failed?take=200");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.EnumerateArray().Select(e => e.GetProperty("id").GetGuid()).ToList();
    }

    private static string GenerateTestToken(string role, Guid? storeId)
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

        if (storeId is Guid sid)
        {
            claims.Add(new Claim("StoreId", sid.ToString()));
        }

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task SeedTestDataAsync()
    {
        await using var context = _fixture.CreateContext();

        // #928: staff tokens are only honoured while their store exists and is active.
        context.Stores.Add(new Store(StoreAId, "Store A", "Addr A", null, null, null, null, null, null, "webhook-admin-a", DateTime.UtcNow));
        context.Stores.Add(new Store(StoreBId, "Store B", "Addr B", null, null, null, null, null, null, "webhook-admin-b", DateTime.UtcNow));

        var failedEvent = new WebhookEvent(
            FailedEventId,
            "MercadoPago",
            "12345",
            "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"12345\"}}",
            DateTime.UtcNow,
            StoreAId);
        failedEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
        failedEvent.MarkFailed("Provider API unavailable.");
        await context.WebhookEvents.AddAsync(failedEvent);

        var processingEvent = new WebhookEvent(
            ProcessingEventId,
            "MercadoPago",
            "22222",
            "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"22222\"}}",
            DateTime.UtcNow,
            StoreAId);
        processingEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
        await context.WebhookEvents.AddAsync(processingEvent);

        var processedEvent = new WebhookEvent(
            ProcessedEventId,
            "MercadoPago",
            "33333",
            "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"33333\"}}",
            DateTime.UtcNow,
            StoreAId);
        processedEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
        processedEvent.MarkProcessed();
        await context.WebhookEvents.AddAsync(processedEvent);

        var storeBEvent = new WebhookEvent(
            StoreBFailedEventId,
            "MercadoPago",
            "44444",
            "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"44444\"}}",
            DateTime.UtcNow,
            StoreBId);
        storeBEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
        storeBEvent.MarkFailed("Store B failure.");
        await context.WebhookEvents.AddAsync(storeBEvent);

        var storelessEvent = new WebhookEvent(
            StorelessFailedEventId,
            "MercadoPago",
            "55555",
            "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"55555\"}}",
            DateTime.UtcNow);
        storelessEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
        storelessEvent.MarkFailed("Store-less failure.");
        await context.WebhookEvents.AddAsync(storelessEvent);

        await context.SaveChangesAsync();
    }
}
