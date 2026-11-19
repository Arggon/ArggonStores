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
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration regression for the POS sale hard-fail on legacy out-of-range
/// stored tax rates (Option A, task-saleitem-taxrate-hardfail; spec
/// product-tax-rate-input-141): the sale is refused at the API boundary with
/// an actionable fix-in-inventory message and no partial state, while the
/// fraction boundaries 0 and 1 keep selling (task boundary acceptance).
/// </summary>
public class SaleTaxRateHardFailTests : IClassFixture<PostgreSqlDatabaseFixture<SaleTaxRateHardFailTests>>, IAsyncLifetime
{
    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid CashierAUserId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111112");
    private static readonly Guid ManagerAUserId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111113");
    private static readonly Guid CategoryId = Guid.Parse("66666666-6666-6666-6666-666666666667");
    private static readonly Guid LegacyRateProductId = Guid.Parse("44444444-aaaa-aaaa-aaaa-444444444445");
    private static readonly Guid ZeroRateProductId = Guid.Parse("44444444-aaaa-aaaa-aaaa-444444444446");
    private static readonly Guid FullRateProductId = Guid.Parse("44444444-aaaa-aaaa-aaaa-444444444447");
    private static readonly Guid OrderId = Guid.Parse("77777777-aaaa-aaaa-aaaa-777777777771");

    private static readonly DateTime T0 = new(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlDatabaseFixture<SaleTaxRateHardFailTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public SaleTaxRateHardFailTests(PostgreSqlDatabaseFixture<SaleTaxRateHardFailTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new TestingPlatformTenantTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await SeedBaseDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    [Fact]
    public async Task PostSale_ProductWithLegacyOutOfRangeTaxRate_Returns400WithInventoryGuidanceAndNoPartialState()
    {
        // The Product entity guards (PR #523) block new out-of-range rows, so the
        // legacy row is simulated the way it exists in production data: written
        // behind the guard, bypassing the entity constructor.
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupContext = setupScope.ServiceProvider.GetRequiredService<PosDbContext>();
            var product = await setupContext.Products.SingleAsync(p => p.Id == LegacyRateProductId);
            setupContext.Entry(product).Property(p => p.TaxRate).CurrentValue = 10m;
            await setupContext.SaveChangesAsync();
        }

        SetAuthorization(CashierAUserId, "Cashier");

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 0m,
            PaymentMethod = "card",
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = LegacyRateProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Inventory", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Legacy Rate Product", body, StringComparison.OrdinalIgnoreCase);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.Equal(0, await context.Sales.CountAsync());
        Assert.Equal(0, await context.SaleItems.CountAsync());
        Assert.Equal(0, await context.StockMovements.CountAsync());
        Assert.Equal(0, await context.CashTransactions.CountAsync());
    }

    [Fact]
    public async Task PostSale_BoundaryTaxRates_ZeroAndOne_StillSell()
    {
        SetAuthorization(CashierAUserId, "Cashier");

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 0m,
            PaymentMethod = "card",
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ZeroRateProductId,
                    Quantity = 1m
                },
                new SaleItemRequest
                {
                    ProductId = FullRateProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(sale);

        // Unit price 10 each, quantity 1: the 0-rate line adds no IVA, the
        // 1-rate line doubles — both boundaries must keep selling.
        Assert.Equal(20m, sale!.SubTotal);
        Assert.Equal(10m, sale.TaxTotal);
        Assert.Equal(30m, sale.Total);
        Assert.Contains(sale.Items, i => i.ProductId == ZeroRateProductId && i.TaxRate == 0m);
        Assert.Contains(sale.Items, i => i.ProductId == FullRateProductId && i.TaxRate == 1m);
    }

    [Fact]
    public async Task PostSale_SubPercentTaxRate_SaleLineSnapshotCarriesTheExactFraction()
    {
        // product-tax-rate-input-141 (sub-percent scale): every line-item snapshot
        // column is decimal(18,4) so an accepted 0.005 product rate survives into the
        // sale line exactly — the decimal(18,2) column used to re-round the snapshot
        // (bug-tax-rate-column-precision-silently-rounds-sub-percent-inputs).
        var subPercentProductId = Guid.NewGuid();
        await using (var setupScope = _factory.Services.CreateAsyncScope())
        {
            var setupContext = setupScope.ServiceProvider.GetRequiredService<PosDbContext>();
            await setupContext.Products.AddAsync(
                new Product(subPercentProductId, "1000000000014", "Sub Percent Rate Product", null, UnitType.Unit, 0.005m, CategoryId, T0, true));
            await setupContext.StoreProducts.AddAsync(new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = StoreAId,
                ProductId = subPercentProductId,
                AddedAt = T0,
                IsActive = true
            });
            await setupContext.StoreInventories.AddAsync(new StoreInventory(Guid.NewGuid(), StoreAId, subPercentProductId, 100m, 10, T0));
            await setupContext.StoreProductPrices.AddAsync(new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = StoreAId,
                ProductId = subPercentProductId,
                Price = 10.00m,
                UpdatedAt = T0
            });
            await setupContext.SaveChangesAsync();
        }

        SetAuthorization(CashierAUserId, "Cashier");

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 0m,
            PaymentMethod = "card",
            Items = [new SaleItemRequest { ProductId = subPercentProductId, Quantity = 1m }]
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(sale);

        // The line snapshot carries 0.005 unrounded, and the money math reads off it:
        // unit price 10 × 0.005 = 0.05 IVA (a decimal(18,2) snapshot would have sold
        // the line at 0.01, i.e. 1% instead of 0.5%).
        var line = Assert.Single(sale!.Items, i => i.ProductId == subPercentProductId);
        Assert.Equal(0.005m, line.TaxRate);
        Assert.Equal(10m, sale.SubTotal);
        Assert.Equal(0.05m, sale.TaxTotal);
        Assert.Equal(10.05m, sale.Total);
    }

    [Fact]
    public async Task PutOrderPaid_OrderWithLegacyOutOfRangeTaxRate_RefusesConversionAndRollsBack()
    {
        // The order→sale conversion is the second sale-creation entry point
        // (OrderService.UpdateOrderStatusAsync → CreateSaleFromOrderAsync): the
        // refusal must abort the paid transition before the sale exists, and the
        // caller's transaction must roll the stock deductions and the status
        // transition back — no partial state.
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupContext = setupScope.ServiceProvider.GetRequiredService<PosDbContext>();
            var product = await setupContext.Products.SingleAsync(p => p.Id == LegacyRateProductId);
            setupContext.Entry(product).Property(p => p.TaxRate).CurrentValue = 10m;

            // Checkout snapshot: the order item carries the stored rate as it
            // was when the order was placed (EcommerceOrderItem is deliberately
            // unguarded, PR #523 scope), so it can be seeded directly.
            var order = new EcommerceOrder(
                OrderId,
                StoreAId,
                Guid.NewGuid(),
                "order-token-legacy-rate",
                "Guest Customer",
                "guest@example.com",
                null,
                FulfillmentMethod.Pickup,
                null,
                null,
                null,
                null,
                null,
                null,
                10.00m,
                100.00m,
                110.00m,
                T0,
                EcommerceOrderStatus.PendingPayment);
            order.Items =
            [
                new EcommerceOrderItem(
                    Guid.NewGuid(),
                    LegacyRateProductId,
                    "Legacy Rate Product",
                    "1000000000011",
                    10.00m,
                    1m,
                    10m,
                    10.00m,
                    100.00m,
                    110.00m)
            ];
            await setupContext.EcommerceOrders.AddAsync(order);
            await setupContext.SaveChangesAsync();
        }

        SetAuthorization(ManagerAUserId, "Manager");

        var response = await _client.PutAsJsonAsync($"/api/storefront/orders/{OrderId}/status", new UpdateOrderStatusRequest { Status = "Paid" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Inventory", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Legacy Rate Product", body, StringComparison.OrdinalIgnoreCase);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var persistedOrder = await context.EcommerceOrders.Include(o => o.Items).SingleAsync(o => o.Id == OrderId);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, persistedOrder.Status);
        var inventory = await context.StoreInventories.SingleAsync(si => si.ProductId == LegacyRateProductId);
        Assert.Equal(100m, inventory.Stock);
        Assert.Equal(0, await context.Sales.CountAsync());
        Assert.Equal(0, await context.SaleItems.CountAsync());
        Assert.Equal(0, await context.StockMovements.CountAsync());
    }

    private void SetAuthorization(Guid userId, string role)
    {
        var token = GenerateTestToken(userId, role);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static string GenerateTestToken(Guid userId, string role)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        const string issuer = "ArggonStores";
        const string audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test-{userId:N}"),
            new(ClaimTypes.Role, role),
            new("StoreId", StoreAId.ToString()),
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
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

    private static async Task SeedBaseDataAsync(PosDbContext context)
    {
        if (await context.Stores.AnyAsync())
        {
            return;
        }

        var category = new Category
        {
            Id = CategoryId,
            Name = "Tax Rate Test Category"
        };

        var store = new Store(StoreAId, "Store A", "123 Store A Ave", null, null, null, null, null, null, "store-a", T0);

        var cashier = new User
        {
            Id = CashierAUserId,
            Username = "cashier-a",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Cashier123!"),
            FullName = "Cashier A",
            Role = UserRole.Cashier,
            StoreId = StoreAId,
            IsActive = true,
            CreatedAt = T0
        };

        var manager = new User
        {
            Id = ManagerAUserId,
            Username = "manager-a",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager A",
            Role = UserRole.Manager,
            StoreId = StoreAId,
            IsActive = true,
            CreatedAt = T0
        };

        await context.Categories.AddAsync(category);
        await context.Stores.AddAsync(store);
        await context.Users.AddAsync(cashier);
        await context.Users.AddAsync(manager);

        foreach (var (productId, barcode, name, taxRate) in new[]
        {
            (LegacyRateProductId, "1000000000011", "Legacy Rate Product", 0.10m),
            (ZeroRateProductId, "1000000000012", "Zero Rate Product", 0m),
            (FullRateProductId, "1000000000013", "Full Rate Product", 1m)
        })
        {
            // Rates 0 and 1 are constructible through the guarded constructor;
            // the legacy out-of-range rate is applied per-test behind the guard.
            await context.Products.AddAsync(new Product(productId, barcode, name, null, UnitType.Unit, taxRate, CategoryId, T0, true));
            await context.StoreProducts.AddAsync(new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = StoreAId,
                ProductId = productId,
                AddedAt = T0,
                IsActive = true
            });
            await context.StoreInventories.AddAsync(new StoreInventory(Guid.NewGuid(), StoreAId, productId, 100m, 10, T0));
            await context.StoreProductPrices.AddAsync(new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = StoreAId,
                ProductId = productId,
                Price = 10.00m,
                UpdatedAt = T0
            });
        }

        await context.SaveChangesAsync();
    }
}
