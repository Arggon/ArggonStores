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
using ArggonStores.Shared.Customers;
using ArggonStores.Shared.Sales;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>story-pos-customer-picker: POS sales linked to a StoreCustomer (null = Consumidor Final).</summary>
public class SaleCustomerTests : IClassFixture<PostgreSqlDatabaseFixture<SaleCustomerTests>>, IAsyncLifetime
{
    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid StoreBId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid CashierAUserId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111111");
    private static readonly Guid ManagerAUserId = Guid.Parse("33333333-aaaa-aaaa-aaaa-333333333333");
    private static readonly Guid CategoryId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid ProductId = Guid.Parse("44444444-aaaa-aaaa-aaaa-444444444444");
    private static readonly Guid OpenShiftId = Guid.Parse("aaaaaaaa-0000-0000-0000-aaaaaaaaaaaa");
    private static readonly Guid CustomerAId = Guid.Parse("c0c0c0c0-aaaa-aaaa-aaaa-c0c0c0c0c0c0");
    private static readonly Guid CustomerBId = Guid.Parse("c0c0c0c0-bbbb-bbbb-bbbb-c0c0c0c0c0c0");

    private static readonly DateTime T0 = new(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlDatabaseFixture<SaleCustomerTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    public SaleCustomerTests(PostgreSqlDatabaseFixture<SaleCustomerTests> fixture)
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
        await context.Stores.AddAsync(new Store(StoreBId, "Store B", "456 Store B Ave", null, null, null, null, null, null, "store-b", T0));
        await context.StoreCustomers.AddRangeAsync(
            new StoreCustomer(CustomerAId, StoreAId, "Lucía Fernández", "27-30123456-4", "lucia@example.com", "11 4444-5555", null),
            new StoreCustomer(CustomerBId, StoreBId, "Otro Cliente", null, null, null, null));
        await context.CashShifts.AddAsync(BuildShift(OpenShiftId, CashierAUserId, CashShiftStatus.Open));
        await context.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    private static CreateSaleRequest Request(Guid? customerId) => new()
    {
        ExternalId = Guid.NewGuid(),
        CashTendered = 100m,
        PaymentMethod = "Cash",
        CustomerId = customerId,
        Items = [new SaleItemRequest { ProductId = ProductId, Quantity = 1m }]
    };

    [Fact]
    public async Task Sale_WithoutCustomer_IsConsumidorFinal()
    {
        SetAuthorization(CashierAUserId, "Cashier");
        var response = await _client.PostAsJsonAsync("/api/sales", Request(null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>();
        Assert.Null(sale!.CustomerId);
        Assert.Null(sale.CustomerName);
    }

    [Fact]
    public async Task Sale_WithCustomer_PersistsSnapshot_AndShowsInStatsAndHistory()
    {
        SetAuthorization(CashierAUserId, "Cashier");
        var response = await _client.PostAsJsonAsync("/api/sales", Request(CustomerAId));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>();
        Assert.Equal(CustomerAId, sale!.CustomerId);
        Assert.Equal("Lucía Fernández", sale.CustomerName);
        Assert.Equal("27-30123456-4", sale.CustomerDocument);

        SetAuthorization(ManagerAUserId, "Manager");
        var list = await _client.GetFromJsonAsync<List<StoreCustomerDto>>("/api/customers");
        var dto = Assert.Single(list!);
        Assert.Equal(1, dto.CounterSaleCount);
        Assert.Equal(sale.Total, dto.TotalSpent);
        Assert.NotNull(dto.LastOrderAt);

        var history = await _client.GetFromJsonAsync<List<StoreCustomerHistoryItem>>($"/api/customers/{CustomerAId}/history");
        var row = Assert.Single(history!);
        Assert.Equal("Mostrador", row.Channel);
        Assert.Equal(sale.ReceiptNumber, row.Reference);
        Assert.Equal("Completada", row.Status);
    }

    [Fact]
    public async Task Sale_WithCustomerFromAnotherStore_Returns400_AndCreatesNothing()
    {
        SetAuthorization(CashierAUserId, "Cashier");
        var response = await _client.PostAsJsonAsync("/api/sales", Request(CustomerBId));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var db = _fixture.CreateContext();
        Assert.False(await db.Sales.AnyAsync());
    }

    [Fact]
    public async Task DeletingCustomer_KeepsSale_WithSnapshot()
    {
        SetAuthorization(CashierAUserId, "Cashier");
        var sale = await (await _client.PostAsJsonAsync("/api/sales", Request(CustomerAId))).Content.ReadFromJsonAsync<SaleResponse>();

        SetAuthorization(ManagerAUserId, "Manager");
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/customers/{CustomerAId}")).StatusCode);

        await using var db = _fixture.CreateContext();
        var persisted = await db.Sales.SingleAsync(s => s.Id == sale!.Id);
        Assert.Null(persisted.CustomerId);
        Assert.Equal("Lucía Fernández", persisted.CustomerName);
    }

    [Fact]
    public async Task Lookup_IsAvailableToCashier_MatchesDniDigits_AndIsStoreScoped()
    {
        SetAuthorization(CashierAUserId, "Cashier");
        var byDigits = await _client.GetFromJsonAsync<List<StoreCustomerLookupDto>>("/api/customers/lookup?q=30123456");
        Assert.Equal(CustomerAId, Assert.Single(byDigits!).Id);
        var byName = await _client.GetFromJsonAsync<List<StoreCustomerLookupDto>>("/api/customers/lookup?q=luc");
        Assert.Single(byName!);
        Assert.Empty((await _client.GetFromJsonAsync<List<StoreCustomerLookupDto>>("/api/customers/lookup?q=otro"))!);
        Assert.Empty((await _client.GetFromJsonAsync<List<StoreCustomerLookupDto>>("/api/customers/lookup?q=l"))!);
        // Full list and history stay manager-only.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/customers/{CustomerAId}/history")).StatusCode);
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
