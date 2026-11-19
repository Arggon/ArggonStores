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
using ArggonStores.Shared.Sales;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// PostgreSQL-backed concurrency test proving that two concurrent storefront
/// order Paid transitions drawing from the last unit of stock cannot oversell.
/// Both transitions validate stock against the same single unit, but the
/// atomic conditional decrement (<see cref="StoreInventoryRepository.TryDeductStockAtomicallyAsync"/>)
/// serializes on the row lock, so exactly one wins and the loser fails with an
/// insufficient-stock 400. EF InMemory cannot exercise this race, so the test
/// runs against a real PostgreSQL instance (shared per-class fixture + factory).
/// </summary>
public class OrderPaidStockConcurrencyPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<OrderPaidStockConcurrencyPostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("cccccccc-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("cccccccc-0000-0000-0000-000000000002");
    private static readonly Guid ManagerUserId = Guid.Parse("cccccccc-0000-0000-0000-000000000003");
    private static readonly Guid ProductId = Guid.Parse("cccccccc-0000-0000-0000-000000000004");
    private static readonly Guid OrderAId = Guid.Parse("cccccccc-0000-0000-0000-000000000005");
    private static readonly Guid OrderBId = Guid.Parse("cccccccc-0000-0000-0000-000000000006");
    private const string StoreSubdomain = "stock-concurrency-test-store";

    private readonly PostgreSqlDatabaseFixture<OrderPaidStockConcurrencyPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    public OrderPaidStockConcurrencyPostgreSqlTests(PostgreSqlDatabaseFixture<OrderPaidStockConcurrencyPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new TestingPlatformTenantTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await SeedTestDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    // ── Tests ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ParallelPaidOrders_YieldExactlyOneDeduction()
    {
        SetAuthorization(ManagerUserId);

        var taskA = _client.PutAsJsonAsync(
            $"/api/storefront/orders/{OrderAId}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });
        var taskB = _client.PutAsJsonAsync(
            $"/api/storefront/orders/{OrderBId}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        await Task.WhenAll(taskA, taskB);

        var responseA = await taskA;
        var responseB = await taskB;

        try
        {
            var responses = new[] { responseA, responseB };
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));

            var loser = responses.Single(r => r.StatusCode == HttpStatusCode.BadRequest);
            var body = await loser.Content.ReadAsStringAsync();
            Assert.Contains("Insufficient stock", body, StringComparison.OrdinalIgnoreCase);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();

            var inventory = await db.StoreInventories.SingleAsync(si => si.StoreId == StoreId && si.ProductId == ProductId);
            Assert.Equal(0m, inventory.Stock);
            Assert.True(inventory.Stock >= 0m);

            Assert.Equal(1, await db.Sales.CountAsync());
            Assert.Equal(1, await db.StockMovements.CountAsync(sm => sm.Type == MovementType.Outbound));
        }
        finally
        {
            responseA.Dispose();
            responseB.Dispose();
        }
    }

    [Fact]
    public async Task LosingPaidOrder_PersistsNothing()
    {
        SetAuthorization(ManagerUserId);

        var taskA = _client.PutAsJsonAsync(
            $"/api/storefront/orders/{OrderAId}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });
        var taskB = _client.PutAsJsonAsync(
            $"/api/storefront/orders/{OrderBId}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        await Task.WhenAll(taskA, taskB);

        var responseA = await taskA;
        var responseB = await taskB;

        try
        {
            var responses = new[] { responseA, responseB };
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));

            var loserResponse = responses.Single(r => r.StatusCode == HttpStatusCode.BadRequest);
            var winnerResponse = responses.Single(r => r.StatusCode == HttpStatusCode.OK);

            var losingOrderId = ReferenceEquals(loserResponse, responseA) ? OrderAId : OrderBId;
            var winningOrderId = ReferenceEquals(winnerResponse, responseA) ? OrderAId : OrderBId;

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();

            var losingOrder = await db.EcommerceOrders.SingleAsync(o => o.Id == losingOrderId);
            Assert.Equal(EcommerceOrderStatus.PendingPayment, losingOrder.Status);

            Assert.False(await db.Sales.AnyAsync(s => s.ExternalId == losingOrderId));
            Assert.True(await db.Sales.AnyAsync(s => s.ExternalId == winningOrderId));
            Assert.Equal(1, await db.Sales.CountAsync());

            Assert.Equal(1, await db.StockMovements.CountAsync(sm => sm.Type == MovementType.Outbound));
            Assert.False(await db.StockMovements.AnyAsync(sm => sm.Notes == $"Ecommerce Order {losingOrder.OrderToken}"));

            var inventory = await db.StoreInventories.SingleAsync(si => si.StoreId == StoreId && si.ProductId == ProductId);
            Assert.Equal(0m, inventory.Stock);
            Assert.True(inventory.Stock >= 0m);
        }
        finally
        {
            responseA.Dispose();
            responseB.Dispose();
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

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

    private static EcommerceOrder CreateOrder(Guid id, string orderToken)
    {
        var now = DateTime.UtcNow;
        return new EcommerceOrder(
            id,
            StoreId,
            Guid.NewGuid(),
            orderToken,
            "Jane Doe",
            "jane@example.com",
            null,
            FulfillmentMethod.Pickup,
            null,
            null,
            null,
            null,
            null,
            null,
            3.99m,
            0.40m,
            4.39m,
            now,
            EcommerceOrderStatus.PendingPayment,
            PaymentStatus.Pending,
            null,
            now)
        {
            Items =
            [
                new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Whole Milk 1L", "7891234567890", 3.99m, 1m, 0.10m, 3.99m, 0.40m, 4.39m)
            ]
        };
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var builder = new TestDataBuilder()
            .WithCategory(CategoryId, "Test Category")
            .WithStore(StoreId, "Stock Concurrency Test Store", "123 Concurrency Ave", StoreSubdomain)
            .WithProduct(ProductId, "7891234567890", "Whole Milk 1L", UnitType.Unit, 0.10m, CategoryId)
            .WithUser(ManagerUserId, $"stock-concurrency-manager{Guid.NewGuid():N}"[..20], "Manager123!", "Stock Concurrency Manager", UserRole.Manager, StoreId)
            .WithStoreProduct(StoreId, ProductId)
            .WithInventory(StoreId, ProductId, 1m, 1)
            .WithPrice(StoreId, ProductId, 3.99m);
        await builder.SaveAsync(context);

        await context.EcommerceOrders.AddRangeAsync(
            CreateOrder(OrderAId, $"CONC-{Guid.NewGuid():N}"),
            CreateOrder(OrderBId, $"CONC-{Guid.NewGuid():N}"));
        await context.SaveChangesAsync();
    }
}
