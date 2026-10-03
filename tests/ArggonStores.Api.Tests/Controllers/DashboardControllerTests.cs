using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Dashboard;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class DashboardControllerTests : IClassFixture<PostgreSqlDatabaseFixture<DashboardControllerTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<DashboardControllerTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly ConcurrentQueue<CapturedLog> _logs = new();
    private readonly DashboardServiceBehavior _serviceBehavior = new();

    private HttpClient _managerClient = null!;
    private static readonly Guid StoreId = Guid.Parse("77777777-7777-7777-7777-777777777777");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public DashboardControllerTests(PostgreSqlDatabaseFixture<DashboardControllerTests> fixture)
    {
        _fixture = fixture;

        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureLogging(logging => logging.AddProvider(new CapturingLoggerProvider(_logs)));

                builder.ConfigureServices(services =>
                {
                    services.AddScoped<IDashboardService>(sp =>
                        _serviceBehavior.Throw
                            ? new ThrowingDashboardService()
                            : new DashboardService(
                                sp.GetRequiredService<IDashboardRepository>(),
                                sp.GetRequiredService<IStoreSettingsRepository>()));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _managerClient = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();

        _managerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", StoreId));
    }

    public async Task DisposeAsync()
    {
        _managerClient.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task GetStats_WhenServiceThrows_Returns500_AndLogsError()
    {
        _serviceBehavior.Throw = true;

        var response = await _managerClient.GetAsync("/api/dashboard/stats");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

        var log = Assert.Single(_logs, l =>
            l.Category == "ArggonStores.Api.Controllers.DashboardController"
            && l.Level == LogLevel.Error);
        Assert.NotNull(log.Exception);
        Assert.Contains("Error getting dashboard stats", log.Message);
    }

    [Fact]
    public async Task GetStats_WithValidManagerToken_Returns200()
    {
        _serviceBehavior.Throw = false;

        var response = await _managerClient.GetAsync("/api/dashboard/stats");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<DashboardStatsResponse>(content, JsonOptions);

        Assert.NotNull(result);
        Assert.Equal(1, result.TotalSkuCount);
    }

    [Fact]
    public async Task GetStats_WithStoreTimezone_TurnoverWindowStartsAtStoreLocalMidnight()
    {
        // With the store timezone configured (America/Argentina/Buenos_Aires,
        // fixed UTC-3) the current turnover window starts at the local
        // midnight 30 local days ago. A sale seeded at exactly that boundary
        // instant counts toward the current window; one second earlier it
        // belongs to the previous window and must not leak in — the window is
        // day-aligned instead of a rolling fractional UTC instant.
        _serviceBehavior.Throw = false;

        var timezone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");
        var localToday = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, timezone).Date;
        var currentWindowStartUtc = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(localToday.AddDays(-30), DateTimeKind.Unspecified), timezone);

        await using (var context = _fixture.CreateContext())
        {
            var settings = new StoreSettings(Guid.NewGuid(), StoreId);
            settings.UpdateTimezone("America/Argentina/Buenos_Aires");
            context.StoreSettings.Add(settings);

            var product = await context.Products.SingleAsync(p => p.Barcode == "DASH_TEST_001");

            var boundarySale = new Sale(
                Guid.NewGuid(), Guid.NewGuid(), StoreId, "R-BOUNDARY", null, null,
                10m, 1m, 11m, 0m, 0m, SaleStatus.Completed, currentWindowStartUtc);
            context.Sales.Add(boundarySale);
            context.SaleItems.Add(new SaleItem(
                Guid.NewGuid(), boundarySale.Id, product.Id, "Milk", "DASH_TEST_001", 10m, 1m, 0.1m));

            var previousWindowSale = new Sale(
                Guid.NewGuid(), Guid.NewGuid(), StoreId, "R-PREVIOUS", null, null,
                10m, 1m, 11m, 0m, 0m, SaleStatus.Completed, currentWindowStartUtc.AddSeconds(-1));
            context.Sales.Add(previousWindowSale);
            context.SaleItems.Add(new SaleItem(
                Guid.NewGuid(), previousWindowSale.Id, product.Id, "Milk", "DASH_TEST_001", 10m, 1m, 0.1m));

            await context.SaveChangesAsync();
        }

        var response = await _managerClient.GetAsync("/api/dashboard/stats");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<DashboardStatsResponse>(content, JsonOptions);

        Assert.NotNull(result);
        // Exactly the boundary sale's 1 unit counts (inventory average 5):
        // the previous-window sale one second earlier does not leak in.
        Assert.Equal(0.2m, result.TurnoverRate);
    }

    private static string GenerateTestToken(string role = "Cashier", Guid? storeId = null)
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

        if (storeId.HasValue)
            claims.Add(new Claim("StoreId", storeId.Value.ToString()));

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
        var dairyCategoryId = Guid.NewGuid();
        var productId = Guid.NewGuid();

        var builder = new TestDataBuilder()
            .WithStore(StoreId, "Dashboard Store", "Addr", "dashboard-store")
            .WithCategory(dairyCategoryId, "Dairy")
            .WithProduct(productId, "DASH_TEST_001", "Milk", UnitType.Unit, 0.1m, dairyCategoryId, true)
            .WithInventory(StoreId, productId, 5m, 10)
            .WithPrice(StoreId, productId, 10m);

        await builder.SaveAsync(_fixture.ConnectionString);
    }

    private sealed class DashboardServiceBehavior
    {
        public bool Throw { get; set; }
    }

    private sealed class ThrowingDashboardService : IDashboardService
    {
        public Task<DashboardStatsResponse> GetStatsAsync(Guid? storeId = null, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Dashboard service failure");
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<CapturedLog> _logs;

        public CapturingLoggerProvider(ConcurrentQueue<CapturedLog> logs)
        {
            _logs = logs;
        }

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _logs);

        public void Dispose()
        {
        }
    }

    private sealed class CapturingLogger : ILogger
    {
        private readonly string _categoryName;
        private readonly ConcurrentQueue<CapturedLog> _logs;

        public CapturingLogger(string categoryName, ConcurrentQueue<CapturedLog> logs)
        {
            _categoryName = categoryName;
            _logs = logs;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            _logs.Enqueue(new CapturedLog(_categoryName, logLevel, formatter(state, exception), exception));
        }
    }

    private sealed record CapturedLog(string Category, LogLevel Level, string Message, Exception? Exception);
}
