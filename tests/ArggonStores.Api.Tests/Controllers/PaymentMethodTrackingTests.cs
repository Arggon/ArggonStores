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
using ArggonStores.Domain.Abstractions;
using ArggonStores.Tests.Common;
using ArggonStores.Shared.Sales;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class PaymentMethodTrackingTests : IClassFixture<PostgreSqlDatabaseFixture<PaymentMethodTrackingTests>>, IAsyncLifetime
{
    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid CashierAUserId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111111");
    private static readonly Guid ManagerAUserId = Guid.Parse("33333333-aaaa-aaaa-aaaa-333333333333");
    private static readonly Guid CategoryId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid ProductId = Guid.Parse("44444444-aaaa-aaaa-aaaa-444444444444");
    private static readonly Guid OpenShiftId = Guid.Parse("aaaaaaaa-0000-0000-0000-aaaaaaaaaaaa");

    private static readonly DateTime T0 = new(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlDatabaseFixture<PaymentMethodTrackingTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public PaymentMethodTrackingTests(PostgreSqlDatabaseFixture<PaymentMethodTrackingTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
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
    public async Task CashSale_PersistsPaymentMethodAsCash()
    {
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupContext = setupScope.ServiceProvider.GetRequiredService<PosDbContext>();
            await setupContext.CashShifts.AddAsync(BuildShift(OpenShiftId, CashierAUserId, CashShiftStatus.Open));
            await setupContext.SaveChangesAsync();
        }

        SetAuthorization(CashierAUserId, "Cashier");

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 100m,
            PaymentMethod = "Cash",
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(sale);
        Assert.Equal("Cash", sale!.PaymentMethod);

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<PosDbContext>();
        var persisted = await db.Sales.FindAsync(sale.Id);
        Assert.NotNull(persisted);
        Assert.Equal(PaymentMethod.Cash, persisted!.PaymentMethod);
    }

    [Fact]
    public async Task CardSale_PersistsPaymentMethodAsCard()
    {
        SetAuthorization(CashierAUserId, "Cashier");

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 0m,
            PaymentMethod = "Card",
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(sale);
        Assert.Equal("Card", sale!.PaymentMethod);

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<PosDbContext>();
        var persisted = await db.Sales.FindAsync(sale.Id);
        Assert.NotNull(persisted);
        Assert.Equal(PaymentMethod.Card, persisted!.PaymentMethod);
    }

    [Fact]
    public async Task UnknownPaymentMethod_ReturnsBadRequest()
    {
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupContext = setupScope.ServiceProvider.GetRequiredService<PosDbContext>();
            await setupContext.CashShifts.AddAsync(BuildShift(OpenShiftId, CashierAUserId, CashShiftStatus.Open));
            await setupContext.SaveChangesAsync();
        }

        SetAuthorization(CashierAUserId, "Cashier");

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 100m,
            PaymentMethod = "Bitcoin",
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Unsupported payment method", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StatsBreakdown_MatchesSeededData()
    {
        await SeedSalesForStatsAsync();

        SetAuthorization(ManagerAUserId, "Manager");

        var response = await _client.GetAsync("/api/sales/stats");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var stats = await response.Content.ReadFromJsonAsync<SalesStatsResponse>(JsonOptions);
        Assert.NotNull(stats);
        Assert.Equal(3, stats!.TransactionCount);

        var cashMethod = stats.ByPaymentMethod.FirstOrDefault(m => m.PaymentMethod == "Cash");
        Assert.NotNull(cashMethod);
        Assert.Equal(2, cashMethod!.TransactionCount);
        Assert.Equal(22m, cashMethod.Revenue);

        var cardMethod = stats.ByPaymentMethod.FirstOrDefault(m => m.PaymentMethod == "Card");
        Assert.NotNull(cardMethod);
        Assert.Equal(1, cardMethod!.TransactionCount);
        Assert.Equal(11m, cardMethod.Revenue);

        Assert.Equal(stats.TotalRevenue, cashMethod.Revenue + cardMethod.Revenue);
        Assert.Equal(stats.TransactionCount, cashMethod.TransactionCount + cardMethod.TransactionCount);
    }

    private async Task SeedSalesForStatsAsync()
    {
        await using var context = _fixture.CreateContext();

        var now = DateTime.UtcNow;
        // Stats window is [month start, now): the sale time must always land
        // strictly inside it. Normal case: 5 minutes ago. Month-boundary edge
        // (first minutes of day 1): use the midpoint of the elapsed month time,
        // which is always strictly between month start and now.
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var saleTime = now.AddMinutes(-5) >= monthStart
            ? now.AddMinutes(-5)
            : monthStart + TimeSpan.FromSeconds((now - monthStart).TotalSeconds / 2);

        var sale1 = BuildSale(Guid.NewGuid(), PaymentMethod.Cash, 11m, 11m, saleTime);
        var sale2 = BuildSale(Guid.NewGuid(), PaymentMethod.Cash, 11m, 11m, saleTime);
        var sale3 = BuildSale(Guid.NewGuid(), PaymentMethod.Card, 11m, 0m, saleTime);

        await context.Sales.AddRangeAsync(sale1, sale2, sale3);
        await context.SaveChangesAsync();
    }

    private static Sale BuildSale(Guid saleId, PaymentMethod method, decimal cashTendered, decimal changeGiven, DateTime createdAt)
    {
        var sale = new Sale(
            saleId,
            Guid.NewGuid(),
            StoreAId,
            $"T001-{createdAt:yyyyMMdd}-{saleId.ToString()[..4]}",
            CashierAUserId,
            "Cashier A",
            10m,
            1m,
            11m,
            cashTendered,
            changeGiven,
            SaleStatus.Completed,
            createdAt,
            paymentMethod: method);
        sale.Items =
        [
            new SaleItem(
                Guid.NewGuid(),
                saleId,
                ProductId,
                "Test Product",
                "1000000000001",
                10.00m,
                1m,
                0.10m)
        ];
        sale.CalculateTotals();
        return sale;
    }

    private static CashShift BuildShift(
        Guid id,
        Guid cashierId,
        CashShiftStatus status)
    {
        return new CashShift
        {
            Id = id,
            StoreId = StoreAId,
            CashierId = cashierId,
            OpenedAt = T0,
            ClosedAt = status == CashShiftStatus.Closed ? T0.AddHours(8) : null,
            OpeningBalance = 100m,
            ExpectedBalance = 100m,
            Status = status,
            Notes = status == CashShiftStatus.Open ? "Open" : "Closed",
            Transactions =
            [
                new CashTransaction
                {
                    Id = Guid.NewGuid(),
                    CashShiftId = id,
                    Type = CashTransactionType.Opening,
                    Amount = 100m,
                    CreatedAt = T0,
                    Notes = "Apertura"
                }
            ]
        };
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
            Name = "Test Category"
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

        var product = new Product(ProductId, "1000000000001", "Test Product", null, UnitType.Unit, 0.10m, CategoryId, T0, true);

        var storeProduct = new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = StoreAId,
            ProductId = ProductId,
            AddedAt = T0,
            IsActive = true
        };

        var inventory = new StoreInventory(Guid.NewGuid(), StoreAId, ProductId, 100m, 10, T0);

        var price = new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = StoreAId,
            ProductId = ProductId,
            Price = 10.00m,
            UpdatedAt = T0
        };

        await context.Categories.AddAsync(category);
        await context.Stores.AddAsync(store);
        await context.Users.AddRangeAsync(cashier, manager);
        await context.Products.AddAsync(product);
        await context.StoreProducts.AddAsync(storeProduct);
        await context.StoreInventories.AddAsync(inventory);
        await context.StoreProductPrices.AddAsync(price);
        await context.SaveChangesAsync();
    }
}
