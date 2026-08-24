using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Shared.Sales;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// PostgreSQL-backed concurrency tests proving that POS sale creation and
/// voiding mutate store stock through atomic conditional operations
/// (<see cref="StoreInventoryRepository.TryDeductStockAtomicallyAsync"/> /
/// <see cref="StoreInventoryRepository.TryRestoreStockAtomicallyAsync"/>):
/// concurrent sales cannot oversell the last unit, a losing sale persists
/// nothing, and mixed concurrent voids/sales preserve the exact stock balance
/// (no lost updates). EF InMemory cannot exercise these races, so the tests
/// run against a real PostgreSQL instance (shared "postgres" collection
/// fixture).
/// </summary>
[Collection(PostgreSqlContainerFixture.CollectionName)]
public class PosSaleStockConcurrencyPostgreSqlTests : IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("cccccccc-0000-0000-0000-000000000101");
    private static readonly Guid CategoryId = Guid.Parse("cccccccc-0000-0000-0000-000000000102");
    private static readonly Guid ManagerUserId = Guid.Parse("cccccccc-0000-0000-0000-000000000103");
    private static readonly Guid ProductId = Guid.Parse("cccccccc-0000-0000-0000-000000000104");
    private const string StoreSubdomain = "pos-sale-concurrency-test-store";
    private const string CardPaymentMethod = "card";

    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _connectionString;
    private HttpClient _client = null!;

    public PosSaleStockConcurrencyPostgreSqlTests(PostgreSqlContainerFixture fixture)
    {
        _connectionString = fixture.GetConnectionString($"pos_sale_concurrency_{Guid.NewGuid():N}");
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
                        ["ConnectionStrings:DefaultConnection"] = _connectionString
                    });
                });

                builder.ConfigureServices(services =>
                {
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
                    services.AddScoped<IPaymentTransactionRepository, PaymentTransactionRepository>();
                    services.AddScoped<ISaleItemRepository, SaleItemRepository>();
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
    public async Task TwoConcurrentSales_OnLastUnit_ExactlyOneSucceeds_AndStockNeverNegative()
    {
        await AddInventoryAsync(1m);
        SetAuthorization(ManagerUserId);

        var externalIdA = Guid.NewGuid();
        var externalIdB = Guid.NewGuid();

        var taskA = PostSaleAsync(externalIdA);
        var taskB = PostSaleAsync(externalIdB);

        await Task.WhenAll(taskA, taskB);

        var responseA = await taskA;
        var responseB = await taskB;

        try
        {
            var responses = new[] { responseA, responseB };
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));

            var loserResponse = responses.Single(r => r.StatusCode == HttpStatusCode.BadRequest);
            var winnerResponse = responses.Single(r => r.StatusCode == HttpStatusCode.Created);

            var loserBody = await loserResponse.Content.ReadAsStringAsync();
            Assert.Contains("Insufficient stock", loserBody, StringComparison.OrdinalIgnoreCase);

            var winningExternalId = ReferenceEquals(winnerResponse, responseA) ? externalIdA : externalIdB;
            var losingExternalId = ReferenceEquals(loserResponse, responseA) ? externalIdA : externalIdB;

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();

            var inventory = await db.StoreInventories.SingleAsync(si => si.StoreId == StoreId && si.ProductId == ProductId);
            Assert.Equal(0m, inventory.Stock);
            Assert.True(inventory.Stock >= 0m);

            Assert.Equal(1, await db.Sales.CountAsync());
            Assert.True(await db.Sales.AnyAsync(s => s.ExternalId == winningExternalId));
            Assert.False(await db.Sales.AnyAsync(s => s.ExternalId == losingExternalId));

            Assert.Equal(1, await db.StockMovements.CountAsync(sm => sm.Type == MovementType.Outbound));
        }
        finally
        {
            responseA.Dispose();
            responseB.Dispose();
        }
    }

    [Fact]
    public async Task ConcurrentMixedVoidsAndSales_PreserveExactStockBalance()
    {
        const int mixedOperationCount = 4;

        await AddInventoryAsync(10m + mixedOperationCount);
        SetAuthorization(ManagerUserId);

        var voidableSaleIds = new List<Guid>();
        for (var i = 0; i < mixedOperationCount; i++)
        {
            var setupResponse = await PostSaleAsync(Guid.NewGuid());
            Assert.Equal(HttpStatusCode.Created, setupResponse.StatusCode);

            var sale = await setupResponse.Content.ReadFromJsonAsync<SaleResponse>();
            Assert.NotNull(sale);
            voidableSaleIds.Add(sale.Id);
            setupResponse.Dispose();
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var stockAtPhaseStart = await db.StoreInventories
            .Where(si => si.StoreId == StoreId && si.ProductId == ProductId)
            .Select(si => si.Stock)
            .SingleAsync();
        Assert.Equal(10m, stockAtPhaseStart);

        var voidTasks = voidableSaleIds
            .Select(id => _client.PostAsync($"/api/sales/{id}/void", null))
            .ToArray();
        var saleTasks = Enumerable.Range(0, mixedOperationCount)
            .Select(_ => PostSaleAsync(Guid.NewGuid()))
            .ToArray();
        var allTasks = voidTasks.Concat(saleTasks).ToArray();

        await Task.WhenAll(allTasks);

        var responses = new HttpResponseMessage[allTasks.Length];

        try
        {
            for (var i = 0; i < allTasks.Length; i++)
            {
                responses[i] = await allTasks[i];
            }

            Assert.All(responses.Take(mixedOperationCount), r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
            Assert.All(responses.Skip(mixedOperationCount), r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));

            var finalStock = await db.StoreInventories
                .Where(si => si.StoreId == StoreId && si.ProductId == ProductId)
                .Select(si => si.Stock)
                .SingleAsync();
            Assert.Equal(10m, finalStock);

            Assert.Equal(mixedOperationCount * 2, await db.Sales.CountAsync());
            Assert.Equal(mixedOperationCount, await db.StockMovements.CountAsync(sm => sm.Type == MovementType.Inbound));
            Assert.Equal(mixedOperationCount * 2, await db.StockMovements.CountAsync(sm => sm.Type == MovementType.Outbound));
        }
        finally
        {
            foreach (var response in responses)
            {
                response?.Dispose();
            }
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<HttpResponseMessage> PostSaleAsync(Guid externalId)
    {
        return await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = externalId,
            PaymentMethod = CardPaymentMethod,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        });
    }

    private async Task AddInventoryAsync(decimal stock)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        await context.StoreInventories.AddAsync(new StoreInventory(Guid.NewGuid(), StoreId, ProductId, stock, 1, DateTime.UtcNow));
        await context.SaveChangesAsync();
    }

    private void SetAuthorization(Guid userId)
    {
        var token = GenerateTestToken(userId, "Manager", StoreId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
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

        await context.Categories.AddAsync(new Category { Id = CategoryId, Name = "Test Category" });

        await context.Stores.AddAsync(new Store(StoreId, "POS Sale Concurrency Test Store", "123 Concurrency Ave", null, null, null, null, null, null, StoreSubdomain, now));

        await context.Products.AddAsync(new Product(ProductId, "7891234567890", "Whole Milk 1L", null, UnitType.Unit, 0.10m, CategoryId, now, true));

        await context.Users.AddAsync(new User
        {
            Id = ManagerUserId,
            Username = $"pos-sale-concurrency-manager{Guid.NewGuid():N}"[..20],
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "POS Sale Concurrency Manager",
            Role = UserRole.Manager,
            StoreId = StoreId,
            IsActive = true,
            CreatedAt = now
        });

        await context.StoreProducts.AddAsync(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductId,
            AddedAt = now,
            IsActive = true
        });

        await context.StoreProductPrices.AddAsync(new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductId,
            Price = 3.99m,
            UpdatedAt = now
        });

        await context.SaveChangesAsync();
    }
}
