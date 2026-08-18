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
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class DashboardControllerTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly ConcurrentQueue<CapturedLog> _logs = new();
    private readonly DashboardServiceBehavior _serviceBehavior = new();

    private HttpClient _managerClient = null!;
    private static readonly Guid StoreId = Guid.Parse("77777777-7777-7777-7777-777777777777");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public DashboardControllerTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((context, config) =>
                {
                    var testConfig = new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test_unused;Username=test;Password=test"
                    };
                    config.AddInMemoryCollection(testConfig);
                });

                builder.ConfigureLogging(logging => logging.AddProvider(new CapturingLoggerProvider(_logs)));

                builder.ConfigureServices(services =>
                {
                    var dbName = $"DashboardTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));

                    services.AddScoped<IDashboardService>(sp =>
                        _serviceBehavior.Throw
                            ? new ThrowingDashboardService()
                            : new DashboardService(sp.GetRequiredService<IDashboardRepository>()));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _managerClient = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();

        await SeedTestDataAsync(context);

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

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        if (await context.Stores.AnyAsync()) return;

        var now = DateTime.UtcNow;

        var store = new Store(StoreId, "Dashboard Store", "Addr", null, null, null, null, null, null, "dashboard-store", now);
        context.Stores.Add(store);

        var category = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        context.Categories.Add(category);

        var product = new Product(Guid.NewGuid(), "DASH_TEST_001", "Milk", null, UnitType.Unit, 0.1m, category.Id, now, true);
        context.Products.Add(product);

        context.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreId, product.Id, 5m, 10, now));
        context.StoreProductPrices.Add(new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = product.Id,
            Price = 10m,
            UpdatedAt = now
        });

        await context.SaveChangesAsync();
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
