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

public class SaleServiceCashTests : IAsyncLifetime
{
    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid CashierAUserId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111111");
    private static readonly Guid ManagerAUserId = Guid.Parse("33333333-aaaa-aaaa-aaaa-333333333333");
    private static readonly Guid CategoryId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid ProductId = Guid.Parse("44444444-aaaa-aaaa-aaaa-444444444444");
    private static readonly Guid OpenShiftId = Guid.Parse("aaaaaaaa-0000-0000-0000-aaaaaaaaaaaa");
    private static readonly Guid ClosedShiftId = Guid.Parse("bbbbbbbb-0000-0000-0000-bbbbbbbbbbbb");
    private static readonly Guid SaleId = Guid.Parse("99999999-9999-9999-9999-999999999999");

    private static readonly DateTime T0 = new(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc);

    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public SaleServiceCashTests()
    {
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
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"SaleServiceCashTestsDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                    services.AddScoped<IStoreInventoryRepository, InMemoryStoreInventoryRepository>();
                    services.AddScoped<IUnitOfWork, InMemoryUnitOfWork>();
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();
        await SeedBaseDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task PostCashSale_WithOpenShift_CreatesSaleAndCashTransaction()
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
        Assert.Equal(11m, sale!.Total);

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<PosDbContext>();
        var shift = await db.CashShifts
            .Include(s => s.Transactions)
            .SingleAsync(s => s.Id == OpenShiftId);
        var saleTxn = shift.Transactions.Single(t => t.Type == CashTransactionType.Sale);
        Assert.Equal(sale.Id, saleTxn.ReferenceId);
        Assert.Equal("Sale", saleTxn.ReferenceType);
        Assert.Equal(11m, saleTxn.Amount);
        Assert.Equal(111m, shift.ExpectedBalance);
    }

    [Fact]
    public async Task PostCashSale_NoOpenShift_Returns400AndNoPartialState()
    {
        SetAuthorization(CashierAUserId, "Cashier");

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 100m,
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
        Assert.Contains("turno", body, StringComparison.OrdinalIgnoreCase);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.Equal(0, await context.Sales.CountAsync());
        Assert.Equal(0, await context.SaleItems.CountAsync());
        Assert.Equal(0, await context.CashTransactions.CountAsync());
        Assert.Equal(0, await context.StockMovements.CountAsync());
    }

    [Fact]
    public async Task PostCashSale_ShiftClosedConcurrently_Returns400AndNoPartialState()
    {
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupContext = setupScope.ServiceProvider.GetRequiredService<PosDbContext>();
            await setupContext.CashShifts.AddAsync(new CashShift
            {
                Id = OpenShiftId,
                StoreId = StoreAId,
                CashierId = CashierAUserId,
                OpenedAt = T0,
                OpeningBalance = 100m,
                ExpectedBalance = 100m,
                Status = CashShiftStatus.Open,
                Notes = "Open shift for cashier A"
            });
            await setupContext.SaveChangesAsync();
        }

        using (var closeScope = _factory.Services.CreateScope())
        {
            var closeContext = closeScope.ServiceProvider.GetRequiredService<PosDbContext>();
            var shift = await closeContext.CashShifts.SingleAsync(s => s.Id == OpenShiftId);
            shift.Status = CashShiftStatus.Closed;
            shift.ClosedAt = T0.AddHours(8);
            await closeContext.SaveChangesAsync();
        }

        SetAuthorization(CashierAUserId, "Cashier");

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 100m,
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
        Assert.Contains("turno", body, StringComparison.OrdinalIgnoreCase);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.Equal(0, await context.Sales.CountAsync());
        Assert.Equal(0, await context.SaleItems.CountAsync());
        Assert.Equal(0, await context.CashTransactions.CountAsync());
        Assert.Equal(0, await context.StockMovements.CountAsync());
    }

    [Fact]
    public async Task VoidSale_OriginatingShiftOpen_RecordsVoidOnThatShift()
    {
        await SeedSaleWithOriginatingShiftAsync(CashShiftStatus.Open, withCurrentShift: false);

        SetAuthorization(ManagerAUserId, "Manager");

        var response = await _client.PostAsync($"/api/sales/{SaleId}/void", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var shift = await context.CashShifts
            .Include(s => s.Transactions)
            .SingleAsync(s => s.Id == OpenShiftId);
        var voidTxn = shift.Transactions.Single(t => t.Type == CashTransactionType.Void);
        Assert.Equal(SaleId, voidTxn.ReferenceId);
        Assert.Equal("Sale", voidTxn.ReferenceType);
        Assert.Equal(11m, voidTxn.Amount);
        Assert.Equal(OpenShiftId, voidTxn.CashShiftId);
    }

    [Fact]
    public async Task VoidSale_OriginatingShiftClosed_CurrentOpen_AbsorbsVoidOnCurrentShift()
    {
        await SeedSaleWithOriginatingShiftAsync(CashShiftStatus.Closed, withCurrentShift: true);

        SetAuthorization(ManagerAUserId, "Manager");

        var response = await _client.PostAsync($"/api/sales/{SaleId}/void", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var openShift = await context.CashShifts
            .Include(s => s.Transactions)
            .SingleAsync(s => s.Id == OpenShiftId);
        var closedShift = await context.CashShifts
            .Include(s => s.Transactions)
            .SingleAsync(s => s.Id == ClosedShiftId);

        var voidTxn = openShift.Transactions.Single(t => t.Type == CashTransactionType.Void);
        Assert.Equal(SaleId, voidTxn.ReferenceId);
        Assert.Equal(OpenShiftId, voidTxn.CashShiftId);
        Assert.DoesNotContain(closedShift.Transactions, t => t.Type == CashTransactionType.Void);
    }

    [Fact]
    public async Task VoidSale_OriginatingShiftClosed_NoOpenShift_Returns400AndNoVoidPersisted()
    {
        await SeedSaleWithOriginatingShiftAsync(CashShiftStatus.Closed, withCurrentShift: false);

        SetAuthorization(ManagerAUserId, "Manager");

        var response = await _client.PostAsync($"/api/sales/{SaleId}/void", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.Equal(0, await context.CashTransactions.CountAsync(t => t.Type == CashTransactionType.Void));
        var sale = await context.Sales.SingleAsync(s => s.Id == SaleId);
        Assert.Equal(SaleStatus.Completed, sale.Status);
    }

    private async Task SeedSaleWithOriginatingShiftAsync(CashShiftStatus originatingStatus, bool withCurrentShift)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var sale = BuildCompletedCashSale(SaleId);
        await context.Sales.AddAsync(sale);

        if (originatingStatus == CashShiftStatus.Open)
        {
            await context.CashShifts.AddAsync(
                BuildShift(OpenShiftId, CashierAUserId, CashShiftStatus.Open, saleId: SaleId));
        }
        else
        {
            await context.CashShifts.AddAsync(
                BuildShift(ClosedShiftId, CashierAUserId, CashShiftStatus.Closed, saleId: SaleId));
        }

        if (withCurrentShift)
        {
            var currentId = originatingStatus == CashShiftStatus.Open ? Guid.NewGuid() : OpenShiftId;
            await context.CashShifts.AddAsync(BuildShift(currentId, CashierAUserId, CashShiftStatus.Open));
        }

        await context.SaveChangesAsync();
    }

    private static Sale BuildCompletedCashSale(Guid saleId)
    {
        var sale = new Sale(
            saleId,
            Guid.NewGuid(),
            StoreAId,
            "T001-20260115-0001",
            CashierAUserId,
            "Cashier A",
            0m,
            0m,
            0m,
            0m,
            0m,
            SaleStatus.Completed,
            T0);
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
        sale.Complete("cash", 11m);
        return sale;
    }

    private static CashShift BuildShift(
        Guid id,
        Guid cashierId,
        CashShiftStatus status,
        Guid? saleId = null,
        decimal openingBalance = 100m)
    {
        var transactions = new List<CashTransaction>
        {
            new()
            {
                Id = Guid.NewGuid(),
                CashShiftId = id,
                Type = CashTransactionType.Opening,
                Amount = openingBalance,
                CreatedAt = T0,
                Notes = "Apertura"
            }
        };

        if (saleId.HasValue)
        {
            transactions.Add(new CashTransaction
            {
                Id = Guid.NewGuid(),
                CashShiftId = id,
                Type = CashTransactionType.Sale,
                Amount = 11m,
                ReferenceType = "Sale",
                ReferenceId = saleId.Value,
                CreatedAt = T0,
                Notes = "cash"
            });
        }

        return new CashShift
        {
            Id = id,
            StoreId = StoreAId,
            CashierId = cashierId,
            OpenedAt = T0,
            ClosedAt = status == CashShiftStatus.Closed ? T0.AddHours(8) : null,
            OpeningBalance = openingBalance,
            ExpectedBalance = openingBalance,
            Status = status,
            Notes = status == CashShiftStatus.Open ? "Open" : "Closed",
            Transactions = transactions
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
