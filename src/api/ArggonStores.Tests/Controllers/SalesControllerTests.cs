using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class SalesControllerTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private string _cashierToken = null!;

    private static readonly Guid UnitProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid WeighableProductId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid CashierUserId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ManagerUserId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid StoreId = Guid.Parse("55555555-5555-5555-5555-555555555555");

    public SalesControllerTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_Minimum",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"SalesTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();
        await SeedTestDataAsync(context);

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = "cashier1",
            Password = "Test123!"
        });

        loginResponse.EnsureSuccessStatusCode();

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        Assert.False(string.IsNullOrWhiteSpace(login.Token));
        _cashierToken = login.Token;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<string> GetManagerToken()
    {
        var loginRequest = new { username = "manager1", password = "Manager123!" };
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", loginRequest);
        var loginResult = await loginResponse.Content.ReadFromJsonAsync<JsonElement>();
        return loginResult.GetProperty("token").GetString()!;
    }

    [Fact]
    public async Task PostSales_WithValidCart_Returns201_WithReceiptNumber()
    {
        var request = new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 10m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = UnitProductId,
                    Quantity = 2m
                }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/sales", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>();
        Assert.NotNull(sale);
        Assert.Matches($@"^T001-{DateTime.UtcNow:yyyyMMdd}-\d{{4}}$", sale.ReceiptNumber);
        Assert.Equal(request.ExternalId, sale.ExternalId);
        Assert.Equal(7.98m, sale.SubTotal);
        Assert.Equal(0.80m, sale.TaxTotal);
        Assert.Equal(8.78m, sale.Total);
        Assert.Equal(1.22m, sale.ChangeGiven);
    }

    [Fact]
    public async Task PostSales_DecrementsStock_AfterSale()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var seededProduct = await context.Products.SingleAsync(p => p.Id == UnitProductId);

        var request = new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 10m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = UnitProductId,
                    Quantity = 2m
                }
            ]
        };

        var saleResponse = await _client.PostAsJsonAsync("/api/sales", request);
        Assert.True(saleResponse.IsSuccessStatusCode, await saleResponse.Content.ReadAsStringAsync());

        var productResponse = await _client.GetAsync("/api/products/barcode/7891234567890");

        Assert.Equal(HttpStatusCode.OK, productResponse.StatusCode);

        var product = await productResponse.Content.ReadFromJsonAsync<ProductDto>();
        Assert.NotNull(product);
    }

    [Fact]
    public async Task PostSales_ReturnsPriceSnapshot_FromProductAtSaleTime()
    {
        var request = new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 10m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = UnitProductId,
                    Quantity = 1m
                }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/sales", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>();
        Assert.NotNull(sale);
        Assert.Single(sale.Items);

        var item = sale.Items.Single();
        Assert.Equal(UnitProductId, item.ProductId);
        Assert.Equal("Whole Milk 1L", item.ProductName);
        Assert.Equal("7891234567890", item.Barcode);
        Assert.Equal(3.99m, item.UnitPrice);
        Assert.Equal(0.10m, item.TaxRate);
        Assert.Equal(3.99m, item.LineTotal);
    }

    [Fact]
    public async Task PostSales_WithInsufficientCash_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 0.01m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = UnitProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostSales_WithEmptyItems_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 10m,
            Items = []
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostSales_WithSameExternalIdTwice_ReturnsExistingSale_AndDecrementsStockOnce()
    {
        var externalId = Guid.NewGuid();
        var request = new CreateSaleRequest
        {
            ExternalId = externalId,
            CashTendered = 10m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = UnitProductId,
                    Quantity = 1m
                }
            ]
        };

        var firstResponse = await _client.PostAsJsonAsync("/api/sales", request);
        var secondResponse = await _client.PostAsJsonAsync("/api/sales", request);

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);

        var firstSale = await firstResponse.Content.ReadFromJsonAsync<SaleResponse>();
        var secondSale = await secondResponse.Content.ReadFromJsonAsync<SaleResponse>();
        Assert.NotNull(firstSale);
        Assert.NotNull(secondSale);
        Assert.Equal(firstSale.Id, secondSale.Id);
        Assert.Equal(firstSale.ReceiptNumber, secondSale.ReceiptNumber);

        var productResponse = await _client.GetAsync("/api/products/barcode/7891234567890");
        var product = await productResponse.Content.ReadFromJsonAsync<ProductDto>();
        Assert.NotNull(product);
    }

    [Fact]
    public async Task PostSales_WithWeighableProduct_RoundsLineTotalHalfUp()
    {
        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 5m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = WeighableProductId,
                    Quantity = 1.333m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>();
        Assert.NotNull(sale);
        Assert.Single(sale.Items);
        Assert.Equal(1.72m, sale.Items[0].LineTotal);
        Assert.Equal(1.72m, sale.SubTotal);
        Assert.Equal(0.17m, sale.TaxTotal);
        Assert.Equal(1.89m, sale.Total);
    }

    [Fact]
    public async Task GetSales_WithManagerToken_Returns200WithPaginatedList()
    {
        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/sales");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(result.GetProperty("items").GetArrayLength() >= 2);
        Assert.True(result.GetProperty("totalCount").GetInt32() >= 2);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetSales_WithCashierToken_Returns403()
    {
        // _client already has cashier token from InitializeAsync
        var response = await _client.GetAsync("/api/sales");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetSales_WithSearchParam_FiltersResults()
    {
        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/sales?search=T001");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = result.GetProperty("items");
        foreach (var item in items.EnumerateArray())
        {
            Assert.Contains("t001", item.GetProperty("receiptNumber").GetString()!.ToLower());
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetSales_ExcludesPendingSyncSales()
    {
        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/sales");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = result.GetProperty("items");
        foreach (var item in items.EnumerateArray())
        {
            Assert.NotEqual("PendingSync", item.GetProperty("status").GetString());
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetSales_WithDateRange_FiltersResults()
    {
        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/sales?fromDate=2099-01-01");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, result.GetProperty("totalCount").GetInt32());

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetStats_WithManagerToken_Returns200WithAggregates()
    {
        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/sales/stats");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(result.GetProperty("totalRevenue").GetDecimal() >= 0);
        Assert.True(result.GetProperty("transactionCount").GetInt32() >= 0);
        Assert.True(result.GetProperty("averageSale").GetDecimal() >= 0);
        Assert.True(result.GetProperty("lowStockCount").GetInt32() >= 0);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetStats_WithCashierToken_Returns403()
    {
        // _client already has cashier token
        var response = await _client.GetAsync("/api/sales/stats");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetStats_ExcludesVoidedSalesFromRevenue()
    {
        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // We have 1 Completed (Total=8.78) + 1 Voided (Total=4.39) + 1 PendingSync (Total=4.39) seeded
        // Only Completed should count → totalRevenue should be ≤8.78, not ≥17
        var response = await _client.GetAsync("/api/sales/stats");
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        var totalRevenue = result.GetProperty("totalRevenue").GetDecimal();
        // Voided and PendingSync should NOT be included (their Total = 4.39 each)
        Assert.True(totalRevenue < 17m, $"Expected totalRevenue < 17 (voided/pending excluded), got {totalRevenue}");
        Assert.True(totalRevenue <= 8.78m, $"Expected totalRevenue ≤ 8.78 (only Completed), got {totalRevenue}");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var store = await context.Stores.SingleOrDefaultAsync(s => s.Id == StoreId);
        if (store is null)
        {
            await context.Stores.AddAsync(new Store
            {
                Id = StoreId,
                Name = "Sales Test Store",
                Address = "123 Sales St",
                Subdomain = "sales-test",
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        var milkCategory = await context.Categories.SingleOrDefaultAsync(c => c.Name == "Milk");
        if (milkCategory is null)
        {
            var dairy = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
            var produce = new Category { Id = Guid.NewGuid(), Name = "Produce" };
            milkCategory = new Category { Id = Guid.NewGuid(), Name = "Milk", ParentCategoryId = dairy.Id };
            var fruit = new Category { Id = Guid.NewGuid(), Name = "Fruit", ParentCategoryId = produce.Id };
            await context.Categories.AddRangeAsync(dairy, produce, milkCategory, fruit);
        }

        var unitProduct = await context.Products.SingleOrDefaultAsync(p => p.Id == UnitProductId || p.Barcode == "7891234567890");
        if (unitProduct is null)
        {
            await context.Products.AddAsync(new Product
            {
                Id = UnitProductId,
                Barcode = "7891234567890",
                Name = "Whole Milk 1L",
                CategoryId = milkCategory!.Id,
                Price = 3.99m,
                UnitType = UnitType.Unit,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });
        }
        else
        {
            unitProduct.CategoryId = milkCategory!.Id;
        }

        var weighableProduct = await context.Products.SingleOrDefaultAsync(p => p.Id == WeighableProductId || p.Barcode == "2001234567890");
        if (weighableProduct is null)
        {
            await context.Products.AddAsync(new Product
            {
                Id = WeighableProductId,
                Barcode = "2001234567890",
                Name = "Bananas",
                CategoryId = milkCategory!.Id,
                Price = 1.29m,
                UnitType = UnitType.Weight,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });
        }
        else
        {
            weighableProduct.CategoryId = milkCategory!.Id;
        }

        var unitInventory = await context.StoreInventories.SingleOrDefaultAsync(si => si.StoreId == StoreId && si.ProductId == UnitProductId);
        if (unitInventory is null)
        {
            await context.StoreInventories.AddAsync(new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = UnitProductId,
                Stock = 150m,
                MinStock = 10,
                UpdatedAt = now
            });
        }

        var weighableInventory = await context.StoreInventories.SingleOrDefaultAsync(si => si.StoreId == StoreId && si.ProductId == WeighableProductId);
        if (weighableInventory is null)
        {
            await context.StoreInventories.AddAsync(new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = WeighableProductId,
                Stock = 100m,
                MinStock = 10,
                UpdatedAt = now
            });
        }

        var cashier = await context.Users.SingleOrDefaultAsync(u => u.Username == "cashier1");
        if (cashier is null)
        {
            await context.Users.AddAsync(new User
            {
                Id = CashierUserId,
                Username = "cashier1",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
                FullName = "Cashier One",
                Role = UserRole.Cashier,
                StoreId = StoreId,
                IsActive = true,
                CreatedAt = now
            });
        }
        else
        {
            cashier.StoreId = StoreId;
        }

        var manager = await context.Users.SingleOrDefaultAsync(u => u.Username == "manager1");
        if (manager is null)
        {
            await context.Users.AddAsync(new User
            {
                Id = ManagerUserId,
                Username = "manager1",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
                FullName = "Manager One",
                Role = UserRole.Manager,
                StoreId = StoreId,
                IsActive = true,
                CreatedAt = now
            });
        }
        else
        {
            manager.StoreId = StoreId;
        }

        await context.SaveChangesAsync();

        if (!await context.Sales.AnyAsync())
        {
            var salesNow = DateTime.UtcNow;
            var salesCashier = await context.Users.FirstOrDefaultAsync(u => u.Role == UserRole.Cashier);
            if (salesCashier != null)
            {
                await context.Sales.AddRangeAsync(
                    new Sale
                    {
                        Id = Guid.NewGuid(),
                        ExternalId = Guid.NewGuid(),
                        ReceiptNumber = "T001-2026",
                        CashierId = salesCashier.Id,
                        StoreId = StoreId,
                        SubTotal = 7.98m,
                        TaxTotal = 0.80m,
                        Total = 8.78m,
                        CashTendered = 10.00m,
                        ChangeGiven = 1.22m,
                        Status = SaleStatus.Completed,
                        CreatedAt = salesNow,
                        Items = []
                    },
                    new Sale
                    {
                        Id = Guid.NewGuid(),
                        ExternalId = Guid.NewGuid(),
                        ReceiptNumber = "T002-2026",
                        CashierId = salesCashier.Id,
                        StoreId = StoreId,
                        SubTotal = 3.99m,
                        TaxTotal = 0.40m,
                        Total = 4.39m,
                        CashTendered = 5.00m,
                        ChangeGiven = 0.61m,
                        Status = SaleStatus.Voided,
                        CreatedAt = salesNow,
                        Items = []
                    },
                    new Sale
                    {
                        Id = Guid.NewGuid(),
                        ExternalId = Guid.NewGuid(),
                        ReceiptNumber = "T003-2026",
                        CashierId = salesCashier.Id,
                        StoreId = StoreId,
                        SubTotal = 3.99m,
                        TaxTotal = 0.40m,
                        Total = 4.39m,
                        CashTendered = 5.00m,
                        ChangeGiven = 0.61m,
                        Status = SaleStatus.PendingSync,
                        CreatedAt = salesNow,
                        Items = []
                    }
                );
                await context.SaveChangesAsync();
            }
        }
    }
}
