using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Application.Marketplace;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// PostgreSQL-backed tests for the marketplace search path that exercises
/// <c>EF.Functions.ILike</c> against the pg_trgm GIN index. EF InMemory cannot
/// translate ILIKE, so this is the only place the production query shape is
/// exercised end-to-end. Uses the shared per-class PostgreSQL fixture + factory.
/// </summary>
public class MarketplaceSearchPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<MarketplaceSearchPostgreSqlTests>>, IAsyncLifetime
{
    // Quoted in the migration so PostgreSQL preserves the case (migration
    // AddPgTrgmExtension). Looked up case-insensitively in the WHERE clause.
    private const string PgTrgmIndexName = "IX_Products_Name_Trgm";

    private readonly PostgreSqlDatabaseFixture<MarketplaceSearchPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly Guid TestStoreId = Guid.Parse("bbbbbbbb-0000-0000-0000-bbbbbbbbbbbb");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public MarketplaceSearchPostgreSqlTests(PostgreSqlDatabaseFixture<MarketplaceSearchPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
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

    /// <summary>
    /// Exercises the production ILIKE path on PostgreSQL. A product whose name
    /// matches but has zero stock (or no price) must be excluded by the
    /// qualifying-products join, even though it is name-matching.
    /// </summary>
    [Fact]
    public async Task Search_QueryMilk_ReturnsOnlyQualifyingMilkProductsWithStoreInfo()
    {
        var response = await _client.GetAsync("/api/marketplace/search?query=milk");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<SearchResult>>(JsonOptions);

        Assert.NotNull(result);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(2, result.Items.Count);
        Assert.All(result.Items, i => Assert.Contains("milk", i.ProductName, StringComparison.OrdinalIgnoreCase));

        // Each returned product must carry its qualifying store(s).
        Assert.All(result.Items, i =>
        {
            Assert.NotEmpty(i.Stores);
            Assert.All(i.Stores, s => Assert.Equal("Marketplace Test Store", s.StoreName));
            Assert.All(i.Stores, s => Assert.Equal("marketplace-test", s.Subdomain));
        });
    }

    /// <summary>
    /// Guards the scalability premise of the PR: the pg_trgm GIN index that the
    /// ILIKE query relies on must actually exist in the schema. The index is
    /// looked up case-insensitively because the migration creates it with an
    /// unquoted name, which PostgreSQL folds to lowercase.
    /// </summary>
    [Fact]
    public async Task PgTrgmIndex_OnProductsName_Exists()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var index = await context.Database
            .SqlQueryRaw<IndexRow>(
                "SELECT indexname AS indexname, indexdef AS indexdef FROM pg_indexes WHERE LOWER(indexname) = 'ix_products_name_trgm'")
            .AsNoTracking()
            .ToListAsync();

        var row = Assert.Single(index);
        Assert.Equal(PgTrgmIndexName, row.IndexName);
        Assert.Contains("USING gin", row.IndexDef, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("gin_trgm_ops", row.IndexDef, StringComparison.OrdinalIgnoreCase);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private sealed class IndexRow
    {
        public string IndexName { get; set; } = string.Empty;
        public string IndexDef { get; set; } = string.Empty;
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        if (await context.Products.AnyAsync()) return;

        var now = DateTime.UtcNow;

        var store = new Store(
            TestStoreId,
            "Marketplace Test Store",
            "456 Market Ave",
            null, null, null, null,
            40.4168, -3.7038,
            "marketplace-test",
            now);

        var dairy = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        await context.Stores.AddAsync(store);
        await context.Categories.AddAsync(dairy);

        var products = new[]
        {
            new Product(Guid.NewGuid(), "7891000000001", "Whole Milk 1L", null, UnitType.Unit, 0.10m, dairy.Id, now, true),
            new Product(Guid.NewGuid(), "7891000000002", "Fresh Milk 500ml", null, UnitType.Unit, 0.10m, dairy.Id, now, true),
            // Name matches but has zero stock → must NOT qualify.
            new Product(Guid.NewGuid(), "7891000000003", "Skimmed Milk 1L", null, UnitType.Unit, 0.10m, dairy.Id, now, true),
            // Name does not match → must be filtered out regardless of stock.
            new Product(Guid.NewGuid(), "2001000000001", "Bananas", null, UnitType.Weight, 0.10m, dairy.Id, now, true)
        };
        await context.Products.AddRangeAsync(products);
        await context.SaveChangesAsync();

        var qualifying = products.Take(2).ToArray();
        var zeroStock = products[2];

        await context.StoreProducts.AddRangeAsync(
            qualifying.Concat([zeroStock]).Select(p => new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = TestStoreId,
                ProductId = p.Id,
                IsActive = true,
                AddedAt = now
            }));

        // Only the two name-matching products have stock > 0; the zero-stock one
        // is linked but out of stock so it must be excluded.
        await context.StoreInventories.AddAsync(
            new StoreInventory(Guid.NewGuid(), TestStoreId, qualifying[0].Id, 10m, 5, now));
        await context.StoreInventories.AddAsync(
            new StoreInventory(Guid.NewGuid(), TestStoreId, qualifying[1].Id, 5m, 3, now));
        await context.StoreInventories.AddAsync(
            new StoreInventory(Guid.NewGuid(), TestStoreId, zeroStock.Id, 0m, 2, now));

        await context.StoreProductPrices.AddRangeAsync(
            qualifying.Select(p => new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = TestStoreId,
                ProductId = p.Id,
                Price = p.Id == qualifying[0].Id ? 2.50m : 1.80m,
                UpdatedAt = now
            }));

        await context.SaveChangesAsync();
    }
}
