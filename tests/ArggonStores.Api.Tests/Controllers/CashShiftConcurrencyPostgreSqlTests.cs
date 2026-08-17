using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// PostgreSQL-backed concurrency tests for the cash shift open/close flow.
/// EF InMemory does not enforce the unique partial index
/// <c>IX_CashShifts_CashierId_StoreId</c> nor the xmin optimistic concurrency
/// token, so the "exactly one open / exactly one close" guarantees must be
/// proven against a real PostgreSQL instance (shared "postgres" collection
/// fixture). Shares the fixture with the other PostgreSQL-backed test classes.
/// </summary>
[Collection(PostgreSqlContainerFixture.CollectionName)]
public class CashShiftConcurrencyPostgreSqlTests : IAsyncLifetime
{
    private const int ParallelRequestCount = 5;
    private const decimal OpeningBalance = 100m;

    private static readonly Guid StoreId = Guid.Parse("ca5f0000-0000-0000-0000-000000000001");
    private static readonly Guid CashierUserId = Guid.Parse("ca5f0000-0000-0000-0000-000000000002");

    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _connectionString;
    private HttpClient _client = null!;

    public CashShiftConcurrencyPostgreSqlTests(PostgreSqlContainerFixture fixture)
    {
        _connectionString = fixture.GetConnectionString($"cash_shift_concurrency_{Guid.NewGuid():N}");
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var testConfig = new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = _connectionString
                    };
                    config.AddInMemoryCollection(testConfig);
                });

                builder.ConfigureServices(services =>
                {
                    // In Testing env, AddInfrastructure skips the Npgsql DbContext — register it against the shared PostgreSQL container
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseNpgsql(_connectionString));
                    services.AddScoped<IStoreRepository, StoreRepository>();
                    services.AddScoped<IUserRepository, UserRepository>();
                    services.AddScoped<IProductRepository, ProductRepository>();
                    services.AddScoped<ICategoryRepository, CategoryRepository>();
                    services.AddScoped<ISaleRepository, SaleRepository>();
                    services.AddScoped<IOrderRepository, OrderRepository>();
                    services.AddScoped<IStoreInventoryRepository, StoreInventoryRepository>();
                    services.AddScoped<IStockMovementRepository, StockMovementRepository>();
                    services.AddScoped<ICartRepository, CartRepository>();
                    services.AddScoped<IStoreProductRepository, StoreProductRepository>();
                    services.AddScoped<IStoreProductPriceRepository, StoreProductPriceRepository>();
                    services.AddScoped<IStorefrontProductRepository, StorefrontProductRepository>();
                    services.AddScoped<IPaymentTransactionRepository, PaymentTransactionRepository>();
                    services.AddScoped<ISaleItemRepository, SaleItemRepository>();
                    services.AddScoped<ICashShiftRepository, CashShiftRepository>();
                    services.AddScoped<ICashTransactionRepository, CashTransactionRepository>();
                    services.AddScoped<IUnitOfWork, UnitOfWork>();
                    services.AddScoped<IStoreProductPriceResolver, StoreProductPriceResolver>();
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.MigrateAsync();

        await SeedTestDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    // ── Tests ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ParallelOpenShifts_YieldsExactlyOneOpenShift()
    {
        var token = GenerateTestToken(CashierUserId, "Cashier", StoreId);

        var requests = Enumerable.Range(0, ParallelRequestCount)
            .Select(_ => PostStartShiftAsync(OpeningBalance, token))
            .ToArray();
        var responses = await Task.WhenAll(requests);

        try
        {
            var created = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
            var badRequests = responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest);
            Assert.Equal(1, created);
            Assert.Equal(ParallelRequestCount - 1, badRequests);

            foreach (var response in responses.Where(r => r.StatusCode == HttpStatusCode.BadRequest))
            {
                var body = await response.Content.ReadAsStringAsync();
                Assert.Contains("Ya tienes un turno abierto", body);
            }

            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var openShifts = await context.CashShifts
                .Where(cs => cs.CashierId == CashierUserId && cs.Status == CashShiftStatus.Open)
                .ToListAsync();
            var openShift = Assert.Single(openShifts);
            Assert.Equal(OpeningBalance, openShift.OpeningBalance);

            var openingTransactions = await context.CashTransactions
                .Where(ct => ct.CashShiftId == openShift.Id && ct.Type == CashTransactionType.Opening)
                .ToListAsync();
            var openingTransaction = Assert.Single(openingTransactions);
            Assert.Equal(OpeningBalance, openingTransaction.Amount);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task ParallelCloses_YieldsExactlyOneClose()
    {
        var token = GenerateTestToken(CashierUserId, "Cashier", StoreId);

        var openResponse = await PostStartShiftAsync(OpeningBalance, token);
        Assert.Equal(HttpStatusCode.Created, openResponse.StatusCode);
        openResponse.Dispose();

        var requests = Enumerable.Range(0, ParallelRequestCount)
            .Select(_ => PostEndShiftAsync(OpeningBalance, token))
            .ToArray();
        var responses = await Task.WhenAll(requests);

        try
        {
            var ok = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
            var badRequests = responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest);
            Assert.Equal(1, ok);
            Assert.Equal(ParallelRequestCount - 1, badRequests);

            foreach (var response in responses.Where(r => r.StatusCode == HttpStatusCode.BadRequest))
            {
                var body = await response.Content.ReadAsStringAsync();
                Assert.Contains("turno", body);
            }

            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var shifts = await context.CashShifts
                .Where(cs => cs.CashierId == CashierUserId)
                .ToListAsync();
            var shift = Assert.Single(shifts);
            Assert.Equal(CashShiftStatus.Closed, shift.Status);
            Assert.NotNull(shift.ClosedAt);
            Assert.Equal(0m, shift.Difference);
            Assert.Equal(OpeningBalance, shift.ClosingBalance);

            var adjustmentCount = await context.CashTransactions.CountAsync(ct =>
                ct.CashShiftId == shift.Id && ct.Type == CashTransactionType.ClosingAdjustment);
            Assert.Equal(0, adjustmentCount);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<HttpResponseMessage> PostStartShiftAsync(decimal openingBalance, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/cash/start-shift");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new StartShiftRequest { OpeningBalance = openingBalance });
        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostEndShiftAsync(decimal closingBalance, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/cash/end-shift");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new EndShiftRequest { ClosingBalance = closingBalance });
        return await _client.SendAsync(request);
    }

    private static string GenerateTestToken(Guid userId, string role, Guid storeId)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        const string issuer = "ArggonStores";
        const string audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test{role.ToLower()}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLower()}"),
            new("StoreId", storeId.ToString()),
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
        if (await context.Stores.AnyAsync()) return;

        var now = DateTime.UtcNow;

        var store = new Store(StoreId, "Concurrency Test Store", "123 Concurrency Ave", null, null, null, null, null, null, "concurrency-test", now);

        var cashier = new User
        {
            Id = CashierUserId,
            Username = $"cashier_{Guid.NewGuid():N}"[..24],
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
            FullName = "Concurrency Cashier",
            Role = UserRole.Cashier,
            StoreId = StoreId,
            IsActive = true,
            CreatedAt = now
        };

        await context.Stores.AddAsync(store);
        await context.Users.AddAsync(cashier);
        await context.SaveChangesAsync();
    }
}
