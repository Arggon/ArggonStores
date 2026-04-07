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

    private static readonly Guid UnitProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid WeighableProductId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid CashierUserId = Guid.Parse("33333333-3333-3333-3333-333333333333");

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
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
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
        saleResponse.EnsureSuccessStatusCode();

        var productResponse = await _client.GetAsync("/api/products/barcode/7891234567890");

        Assert.Equal(HttpStatusCode.OK, productResponse.StatusCode);

        var product = await productResponse.Content.ReadFromJsonAsync<ProductDto>();
        Assert.NotNull(product);
        Assert.Equal(148m, product.Stock);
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
        Assert.Equal(149m, product.Stock);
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

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        if (await context.Users.AnyAsync() || await context.Products.AnyAsync())
        {
            return;
        }

        var now = DateTime.UtcNow;

        var dairy = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Dairy"
        };

        var produce = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Produce"
        };

        var milk = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Milk",
            ParentCategoryId = dairy.Id
        };

        var fruit = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Fruit",
            ParentCategoryId = produce.Id
        };

        await context.Categories.AddRangeAsync(dairy, produce, milk, fruit);

        await context.Products.AddRangeAsync(
            new Product
            {
                Id = UnitProductId,
                Barcode = "7891234567890",
                Name = "Whole Milk 1L",
                CategoryId = milk.Id,
                Price = 3.99m,
                Stock = 150m,
                UnitType = UnitType.Unit,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new Product
            {
                Id = WeighableProductId,
                Barcode = "2001234567890",
                Name = "Bananas",
                CategoryId = fruit.Id,
                Price = 1.29m,
                Stock = 100m,
                UnitType = UnitType.Weight,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });

        await context.Users.AddAsync(new User
        {
            Id = CashierUserId,
            Username = "cashier1",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
            FullName = "Cashier One",
            Role = UserRole.Cashier,
            IsActive = true,
            CreatedAt = now
        });

        await context.SaveChangesAsync();
    }
}
