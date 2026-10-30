using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using ArggonStores.Application.Sales;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared;
using ArggonStores.Shared.Sales;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// PostgreSQL-backed tests for the receipt-number collision mitigation
/// (bug-receipt-collision-race-surfaces-as-unhandled-500): a same-store sale
/// whose COUNT-based receipt number is already taken by a committed sale must
/// retry with a re-read count and succeed, and a persistently contested
/// receipt must surface as HTTP 409 (typed conflict), never a 500.
/// </summary>
public class ReceiptCollisionPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<ReceiptCollisionPostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("cccccccc-0000-0000-0000-000000000201");
    private static readonly Guid CategoryId = Guid.Parse("cccccccc-0000-0000-0000-000000000202");
    private static readonly Guid ManagerUserId = Guid.Parse("cccccccc-0000-0000-0000-000000000203");
    private static readonly Guid ProductId = Guid.Parse("cccccccc-0000-0000-0000-000000000204");
    private const string StoreSubdomain = "receipt-collision-test-store";

    private readonly PostgreSqlDatabaseFixture<ReceiptCollisionPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    public ReceiptCollisionPostgreSqlTests(PostgreSqlDatabaseFixture<ReceiptCollisionPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = new TestingPlatformTenantTestFactory(fixture.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await SeedTestDataAsync(context);

        await context.StoreInventories.AddAsync(
            new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 10m, 1, DateTime.UtcNow));
        await context.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    // ── Tests ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CreateSale_ReceiptNumberAlreadyTaken_RetriesWithBumpedNumberAndSucceeds()
    {
        // Pre-commit a sale holding the receipt number the next sale's
        // COUNT-based numbering will compute for today (no store timezone
        // configured → UTC day bucket, sequence = COUNT + 1 = 1).
        var collidingReceipt = $"T001-{DateTime.UtcNow:yyyyMMdd}-0001";
        await SeedSaleWithReceiptAsync(collidingReceipt);

        SetAuthorization(ManagerUserId);

        var response = await PostSaleAsync(Guid.NewGuid());

        try
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);

            var sale = await response.Content.ReadFromJsonAsync<SaleResponse>();
            Assert.NotNull(sale);
            Assert.NotEqual(collidingReceipt, sale.ReceiptNumber);
            Assert.EndsWith("-0002", sale.ReceiptNumber);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();

            // Both receipts persisted, no duplicates under the unique index.
            var receipts = await db.Sales.Select(s => s.ReceiptNumber).OrderBy(r => r).ToListAsync();
            Assert.Equal(2, receipts.Count);
            Assert.Equal(receipts.Distinct().Count(), receipts.Count);
            Assert.Contains(collidingReceipt, receipts);
        }
        finally
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task CreateSale_ExhaustedReceiptRetries_Returns409Not500()
    {
        // Replace ISaleService with a stub that simulates the retry budget being
        // exhausted (typed ReceiptNumberConflictException) and assert the API
        // maps it to 409 Conflict instead of the unhandled 500 path.
        var factory = new ConflictSaleServiceTestFactory(_fixture.ConnectionString);
        using var client = factory.CreateClient();
        var token = GenerateTestToken(ManagerUserId, "Manager", StoreId);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            PaymentMethod = "card",
            Items = [new SaleItemRequest { ProductId = ProductId, Quantity = 1m }]
        });

        try
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        }
        finally
        {
            await factory.DisposeAsync();
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private sealed class ConflictSaleService : ISaleService
    {
        public Task<CreateSaleResult?> CreateSaleAsync(Guid storeId, CreateSaleRequest request, Guid cashierId, CancellationToken cancellationToken = default)
            => throw new ReceiptNumberConflictException("No se pudo asignar un número de recibo único después de varios intentos. Reintentá la venta.");

        public Task<SaleResponse> VoidSaleAsync(Guid saleId, Guid userId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<PaginatedResponse<SaleResponse>> GetSalesAsync(string? search, int page, int pageSize, DateTime? fromDate, DateTime? toDate, Guid? storeId = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<SalesStatsResponse> GetSalesStatsAsync(Guid? storeId = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<SaleResponse?> GetSaleByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<SaleResponse?> GetSaleByExternalIdAsync(Guid externalId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<SaleResponse> CreateSaleFromOrderAsync(EcommerceOrder order, string? processedByUserId, bool stockMovementAlreadyRecorded, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    private sealed class ConflictSaleServiceTestFactory : IntegrationTestFactory
    {
        public ConflictSaleServiceTestFactory(string connectionString) : base(connectionString)
        {
        }

        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISaleService>();
                services.AddSingleton<ISaleService>(new ConflictSaleService());
            });
        }
    }

    private async Task<HttpResponseMessage> PostSaleAsync(Guid externalId)
    {
        return await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = externalId,
            PaymentMethod = "card",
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

    private async Task SeedSaleWithReceiptAsync(string receiptNumber)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var sale = new Sale(
            Guid.NewGuid(),
            Guid.NewGuid(),
            StoreId,
            receiptNumber,
            ManagerUserId,
            "POS Receipt Collision Manager",
            3.99m,
            0m,
            3.99m,
            0m,
            0m,
            SaleStatus.Completed,
            DateTime.UtcNow);
        sale.Complete(PaymentMethod.Card, 0m);

        await context.Sales.AddAsync(sale);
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

        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials));
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var builder = new TestDataBuilder()
            .WithCategory(CategoryId, "Test Category")
            .WithStore(StoreId, "Receipt Collision Test Store", "456 Collision Ave", StoreSubdomain)
            .WithProduct(ProductId, "7891234567901", "Empanada", UnitType.Unit, 0.10m, CategoryId)
            .WithUser(ManagerUserId, $"receipt-collision-manager{Guid.NewGuid():N}"[..20], "Manager123!", "POS Receipt Collision Manager", UserRole.Manager, StoreId)
            .WithStoreProduct(StoreId, ProductId)
            .WithPrice(StoreId, ProductId, 3.99m);

        await builder.SaveAsync(context);
    }
}
