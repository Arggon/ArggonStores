using System.Net;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Products;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared;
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
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired",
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
        Assert.False(string.IsNullOrWhiteSpace(login.AccessToken));
        _cashierToken = login.AccessToken;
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
        return loginResult.GetProperty("accessToken").GetString()!;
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
    public async Task PostSales_SavesCashierName_FromAuthenticatedUser()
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
        
        // The cashier name should match the authenticated user's FullName ("Cashier One")
        Assert.Equal("Cashier One", sale.CashierName);
    }

    [Fact]
    public async Task PostSales_CashierNameDoesNotFallbackToUnknown_WhenUserExists()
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
        
        // Should NOT be Unknown - should be the actual cashier name
        Assert.NotEqual("Unknown", sale.CashierName);
        Assert.False(string.IsNullOrWhiteSpace(sale.CashierName));
    }

    [Fact]
    public async Task GetSales_ReturnsCashierName_InSaleList()
    {
        // First create a sale
        var createRequest = new CreateSaleRequest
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

        var createResponse = await _client.PostAsJsonAsync("/api/sales", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var createdSale = await createResponse.Content.ReadFromJsonAsync<SaleResponse>();
        Assert.NotNull(createdSale);

        // Now get the sales list
        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var getResponse = await _client.GetAsync("/api/sales");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        var result = await getResponse.Content.ReadFromJsonAsync<JsonElement>();
        var items = result.GetProperty("items");

        // Find our sale in the list
        var foundSale = items.EnumerateArray()
            .FirstOrDefault(s => s.GetProperty("receiptNumber").GetString() == createdSale.ReceiptNumber);

        Assert.True(foundSale.ValueKind == JsonValueKind.Object, "Sale should be found in list");
        
        // Verify cashier name is present and not Unknown
        var cashierName = foundSale.GetProperty("cashierName").GetString();
        Assert.Equal("Cashier One", cashierName);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task PostSales_DecrementsStock_AfterSale()
    {
        const string barcode = "7891234567890";
        var initialStock = await GetInventoryStockByBarcodeAsync(barcode);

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

        var sale = await saleResponse.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(sale);

        var finalStock = await GetInventoryStockByBarcodeAsync(barcode);

        Assert.Equal(initialStock - request.Items[0].Quantity, finalStock);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var movements = await context.StockMovements
            .AsNoTracking()
            .Where(sm => sm.StoreId == StoreId
                && sm.ProductId == UnitProductId
                && sm.Type == MovementType.Outbound
                && sm.Notes == $"POS Sale {sale.ReceiptNumber}")
            .ToListAsync();

        Assert.Single(movements);
        Assert.Equal(2m, movements[0].Quantity);
        Assert.Equal(MovementType.Outbound, movements[0].Type);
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
    public async Task PostSales_WithCardPayment_NoCashTendered_Returns201()
    {
        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 0,
            PaymentMethod = "card",
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = UnitProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>();
        Assert.NotNull(sale);
        Assert.Equal("card", sale.PaymentMethod);
        Assert.Equal(0, sale.CashTendered);
        Assert.Equal(0, sale.ChangeGiven);
        Assert.Equal("Completed", sale.Status);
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
    public async Task PostSales_WithUserWithoutStore_Returns403()
    {
        var username = $"manager-no-store-{Guid.NewGuid():N}";
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

            await context.Users.AddAsync(new User
            {
                Id = Guid.NewGuid(),
                Username = username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
                FullName = "Manager Without Store",
                Role = UserRole.Manager,
                StoreId = null,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
        }

        using var noStoreClient = _factory.CreateClient();
        var loginResponse = await noStoreClient.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = username,
            Password = "Manager123!"
        });

        loginResponse.EnsureSuccessStatusCode();

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(login);
        Assert.False(string.IsNullOrWhiteSpace(login.AccessToken));

        noStoreClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        var response = await noStoreClient.PostAsJsonAsync("/api/sales", new CreateSaleRequest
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
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PostSales_WithInsufficientStock_Returns400AndDoesNotChangeInventory()
    {
        var productId = await CreateTestProductAsync(stock: 5m);

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 50m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = productId,
                    Quantity = 10m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var stock = await context.StoreInventories
            .Where(si => si.StoreId == StoreId && si.ProductId == productId)
            .Select(si => si.Stock)
            .SingleAsync();

        Assert.Equal(5m, stock);
        Assert.Empty(await context.StockMovements.Where(sm => sm.StoreId == StoreId && sm.ProductId == productId).ToListAsync());
    }

    [Fact]
    public async Task PostSales_WithNonexistentProduct_Returns400AndDoesNotChangeInventory()
    {
        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 50m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = Guid.NewGuid(),
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        Assert.Empty(await context.StockMovements.Where(sm => sm.StoreId == StoreId).ToListAsync());
    }

    [Fact]
    public async Task PostSales_WithInactiveProduct_Returns400()
    {
        Guid productId;

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var category = await context.Categories.SingleAsync(c => c.Name == "Milk");
            productId = Guid.NewGuid();

            await context.Products.AddAsync(new Product
            {
                Id = productId,
                Barcode = $"8{productId:N}"[..13],
                Name = $"Inactive Product {productId:N}"[..24],
                CategoryId = category.Id,
                Price = 1.00m,
                UnitType = UnitType.Unit,
                TaxRate = 0.10m,
                IsActive = false,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
        }

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 50m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = productId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("Product not found.", content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PostSales_WithZeroQuantity_Returns400AndDoesNotChangeInventory()
    {
        var productId = await CreateTestProductAsync(stock: 5m);

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 50m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = productId,
                    Quantity = 0m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var stock = await context.StoreInventories
            .Where(si => si.StoreId == StoreId && si.ProductId == productId)
            .Select(si => si.Stock)
            .SingleAsync();

        Assert.Equal(5m, stock);
        Assert.Empty(await context.StockMovements.Where(sm => sm.StoreId == StoreId && sm.ProductId == productId).ToListAsync());
    }

    [Fact]
    public async Task PostSales_WithSameExternalIdTwice_ReturnsExistingSale_AndDecrementsStockOnce()
    {
        const string barcode = "7891234567890";
        var initialStock = await GetInventoryStockByBarcodeAsync(barcode);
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

        var finalStock = await GetInventoryStockByBarcodeAsync(barcode);
        Assert.Equal(initialStock - request.Items[0].Quantity, finalStock);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var movements = await context.StockMovements
            .AsNoTracking()
            .Where(sm => sm.StoreId == StoreId
                && sm.ProductId == UnitProductId
                && sm.Type == MovementType.Outbound
                && sm.Notes == $"POS Sale {firstSale.ReceiptNumber}")
            .ToListAsync();

        Assert.Single(movements);
        Assert.Equal(request.Items[0].Quantity, movements[0].Quantity);
        Assert.Equal(MovementType.Outbound, movements[0].Type);
    }

    private async Task<decimal> GetInventoryStockByBarcodeAsync(string barcode)
    {
        var productResponse = await _client.GetAsync($"/api/products/barcode/{barcode}");

        Assert.Equal(HttpStatusCode.OK, productResponse.StatusCode);

        var product = await productResponse.Content.ReadFromJsonAsync<ProductDto>(JsonOptions);
        Assert.NotNull(product);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        return await context.StoreInventories
            .Where(si => si.StoreId == StoreId && si.ProductId == product.Id)
            .Select(si => si.Stock)
            .SingleAsync();
    }

    private async Task<Guid> CreateTestProductAsync(decimal stock)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var category = await context.Categories.SingleAsync(c => c.Name == "Milk");
        var productId = Guid.NewGuid();

        await context.Products.AddAsync(new Product
        {
            Id = productId,
            Barcode = $"9{productId:N}"[..13],
            Name = $"Test Product {productId:N}"[..24],
            CategoryId = category.Id,
            Price = 1.00m,
            UnitType = UnitType.Unit,
            TaxRate = 0.10m,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });

        await context.StoreInventories.AddAsync(new StoreInventory
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = productId,
            Stock = stock,
            MinStock = 1,
            UpdatedAt = DateTime.UtcNow
        });

        await context.SaveChangesAsync();

        return productId;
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
    public async Task VoidSale_WithManagerToken_Returns200_AndRestoresStock()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var initialUnitStock = await context.StoreInventories
            .Where(si => si.StoreId == StoreId && si.ProductId == UnitProductId)
            .Select(si => si.Stock)
            .SingleAsync();
        var initialWeighableStock = await context.StoreInventories
            .Where(si => si.StoreId == StoreId && si.ProductId == WeighableProductId)
            .Select(si => si.Stock)
            .SingleAsync();

        var createResponse = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 10m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = UnitProductId,
                    Quantity = 1m
                },
                new SaleItemRequest
                {
                    ProductId = WeighableProductId,
                    Quantity = 2m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var createdSale = await createResponse.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(createdSale);

        var stockAfterSale = await context.StoreInventories
            .Where(si => si.StoreId == StoreId && si.ProductId == UnitProductId)
            .Select(si => si.Stock)
            .SingleAsync();
        var weighableStockAfterSale = await context.StoreInventories
            .Where(si => si.StoreId == StoreId && si.ProductId == WeighableProductId)
            .Select(si => si.Stock)
            .SingleAsync();
        Assert.Equal(initialUnitStock - 1m, stockAfterSale);
        Assert.Equal(initialWeighableStock - 2m, weighableStockAfterSale);

        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var voidResponse = await _client.PostAsync($"/api/sales/{createdSale.Id}/void", null);

        Assert.Equal(HttpStatusCode.OK, voidResponse.StatusCode);

        var voidedSale = await voidResponse.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(voidedSale);
        Assert.Equal(createdSale.Id, voidedSale.Id);
        Assert.Equal("Voided", voidedSale.Status);

        var saleEntity = await context.Sales.AsNoTracking().SingleAsync(s => s.Id == createdSale.Id);
        Assert.Equal("Voided", saleEntity.Status.ToString());

        var movements = await context.StockMovements
            .AsNoTracking()
            .Where(sm => sm.StoreId == StoreId && sm.Notes == $"POS Sale voided: {createdSale.ReceiptNumber}")
            .ToListAsync();
        Assert.Equal(2, movements.Count);
        Assert.All(movements, movement => Assert.Equal(MovementType.Inbound, movement.Type));
        Assert.Contains(movements, movement => movement.ProductId == UnitProductId && movement.Quantity == 1m);
        Assert.Contains(movements, movement => movement.ProductId == WeighableProductId && movement.Quantity == 2m);

        var stockAfterVoid = await context.StoreInventories
            .Where(si => si.StoreId == StoreId && si.ProductId == UnitProductId)
            .Select(si => si.Stock)
            .SingleAsync();
        var weighableStockAfterVoid = await context.StoreInventories
            .Where(si => si.StoreId == StoreId && si.ProductId == WeighableProductId)
            .Select(si => si.Stock)
            .SingleAsync();
        Assert.Equal(initialUnitStock, stockAfterVoid);
        Assert.Equal(initialWeighableStock, weighableStockAfterVoid);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task VoidSale_NonExistentSale_Returns404()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var targetSale = await context.Sales.Include(s => s.Items).SingleAsync(s => s.Status == SaleStatus.Completed);
        var targetSaleStatusBefore = targetSale.Status;
        var stockBefore = await context.StoreInventories
            .Where(si => si.StoreId == targetSale.StoreId && targetSale.Items.Select(i => i.ProductId).Contains(si.ProductId))
            .Select(si => new { si.ProductId, si.Stock })
            .ToListAsync();
        var stockMovementsBefore = await context.StockMovements.CountAsync();

        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.PostAsync($"/api/sales/{Guid.NewGuid()}/void", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        var targetSaleAfter = await context.Sales.AsNoTracking().SingleAsync(s => s.Id == targetSale.Id);
        Assert.Equal(targetSaleStatusBefore, targetSaleAfter.Status);
        foreach (var item in targetSale.Items)
        {
            var stockEntry = stockBefore.Single(si => si.ProductId == item.ProductId);
            var currentStock = await context.StoreInventories
                .Where(si => si.StoreId == targetSale.StoreId && si.ProductId == item.ProductId)
                .Select(si => si.Stock)
                .SingleAsync();
            Assert.Equal(stockEntry.Stock, currentStock);
        }
        Assert.Equal(stockMovementsBefore, await context.StockMovements.CountAsync());

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task VoidSale_AlreadyVoidedSale_Returns400()
    {
        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var createResponse = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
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
        });

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var createdSale = await createResponse.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(createdSale);

        var firstVoid = await _client.PostAsync($"/api/sales/{createdSale.Id}/void", null);
        Assert.Equal(HttpStatusCode.OK, firstVoid.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var saleBeforeSecondVoid = await context.Sales.Include(s => s.Items).AsNoTracking().SingleAsync(s => s.Id == createdSale.Id);
        var stockBefore = await context.StoreInventories
            .Where(si => si.StoreId == saleBeforeSecondVoid.StoreId && saleBeforeSecondVoid.Items.Select(i => i.ProductId).Contains(si.ProductId))
            .Select(si => new { si.ProductId, si.Stock })
            .ToListAsync();
        var stockMovementsBefore = await context.StockMovements.CountAsync();

        var secondVoid = await _client.PostAsync($"/api/sales/{createdSale.Id}/void", null);
        Assert.Equal(HttpStatusCode.BadRequest, secondVoid.StatusCode);

        var saleAfterSecondVoid = await context.Sales.AsNoTracking().SingleAsync(s => s.Id == createdSale.Id);
        Assert.Equal(saleBeforeSecondVoid.Status, saleAfterSecondVoid.Status);
        foreach (var item in saleBeforeSecondVoid.Items)
        {
            var stockEntry = stockBefore.Single(si => si.ProductId == item.ProductId);
            var currentStock = await context.StoreInventories
                .Where(si => si.StoreId == saleBeforeSecondVoid.StoreId && si.ProductId == item.ProductId)
                .Select(si => si.Stock)
                .SingleAsync();
            Assert.Equal(stockEntry.Stock, currentStock);
        }
        Assert.Equal(stockMovementsBefore, await context.StockMovements.CountAsync());

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task VoidSale_NonCompletedSale_Returns400()
    {
        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var pendingSale = await context.Sales.Include(s => s.Items).SingleAsync(s => s.Status == SaleStatus.PendingSync);
        var pendingSaleStatusBefore = pendingSale.Status;
        var stockBefore = await context.StoreInventories
            .Where(si => si.StoreId == pendingSale.StoreId && pendingSale.Items.Select(i => i.ProductId).Contains(si.ProductId))
            .Select(si => new { si.ProductId, si.Stock })
            .ToListAsync();
        var stockMovementsBefore = await context.StockMovements.CountAsync();

        var response = await _client.PostAsync($"/api/sales/{pendingSale.Id}/void", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var pendingSaleAfter = await context.Sales.AsNoTracking().SingleAsync(s => s.Id == pendingSale.Id);
        Assert.Equal(pendingSaleStatusBefore, pendingSaleAfter.Status);
        foreach (var item in pendingSale.Items)
        {
            var stockEntry = stockBefore.Single(si => si.ProductId == item.ProductId);
            var currentStock = await context.StoreInventories
                .Where(si => si.StoreId == pendingSale.StoreId && si.ProductId == item.ProductId)
                .Select(si => si.Stock)
                .SingleAsync();
            Assert.Equal(stockEntry.Stock, currentStock);
        }
        Assert.Equal(stockMovementsBefore, await context.StockMovements.CountAsync());

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task VoidSale_WrongStoreManager_Returns404()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var altStoreId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        if (!await context.Stores.AnyAsync(s => s.Id == altStoreId))
        {
            await context.Stores.AddAsync(new Store
            {
                Id = altStoreId,
                Name = "Alt Sales Test Store",
                Address = "999 Other St",
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });
            await context.SaveChangesAsync();
        }

        var manager = await context.Users.SingleAsync(u => u.Username == "manager1");
        manager.StoreId = altStoreId;

        var sale = new Sale
        {
            Id = Guid.NewGuid(),
            ExternalId = Guid.NewGuid(),
            ReceiptNumber = "TALT-2026",
            CashierId = null,
            StoreId = StoreId,
            SubTotal = 3.99m,
            TaxTotal = 0.40m,
            Total = 4.39m,
            CashTendered = 10m,
            ChangeGiven = 5.61m,
            Status = SaleStatus.Completed,
            CreatedAt = now,
            Items =
            [
                new SaleItem
                {
                    Id = Guid.NewGuid(),
                    SaleId = Guid.NewGuid(),
                    ProductId = UnitProductId,
                    ProductName = "Whole Milk 1L",
                    Barcode = "7891234567890",
                    UnitPrice = 3.99m,
                    Quantity = 1m,
                    TaxRate = 0.10m,
                    LineTotal = 4.39m
                }
            ]
        };
        sale.Items.Single().SaleId = sale.Id;
        context.Sales.Add(sale);
        await context.SaveChangesAsync();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await GetManagerToken());
        var saleBefore = await context.Sales.Include(s => s.Items).AsNoTracking().SingleAsync(s => s.Id == sale.Id);
        var stockBefore = await context.StoreInventories
            .Where(si => si.StoreId == saleBefore.StoreId && saleBefore.Items.Select(i => i.ProductId).Contains(si.ProductId))
            .Select(si => new { si.ProductId, si.Stock })
            .ToListAsync();
        var stockMovementsBefore = await context.StockMovements.CountAsync();
        var wrongStoreManagerResponse = await _client.PostAsync($"/api/sales/{sale.Id}/void", null);

        Assert.Equal(HttpStatusCode.NotFound, wrongStoreManagerResponse.StatusCode);

        var saleAfter = await context.Sales.AsNoTracking().SingleAsync(s => s.Id == sale.Id);
        Assert.Equal(saleBefore.Status, saleAfter.Status);
        foreach (var item in saleBefore.Items)
        {
            var stockEntry = stockBefore.Single(si => si.ProductId == item.ProductId);
            var currentStock = await context.StoreInventories
                .Where(si => si.StoreId == saleBefore.StoreId && si.ProductId == item.ProductId)
                .Select(si => si.Stock)
                .SingleAsync();
            Assert.Equal(stockEntry.Stock, currentStock);
        }
        Assert.Equal(stockMovementsBefore, await context.StockMovements.CountAsync());

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task VoidSale_Unauthenticated_Returns401()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var targetSale = await context.Sales.Include(s => s.Items).SingleAsync(s => s.Status == SaleStatus.Completed);
        var targetSaleStatusBefore = targetSale.Status;
        var stockBefore = await context.StoreInventories
            .Where(si => si.StoreId == targetSale.StoreId && targetSale.Items.Select(i => i.ProductId).Contains(si.ProductId))
            .Select(si => new { si.ProductId, si.Stock })
            .ToListAsync();
        var stockMovementsBefore = await context.StockMovements.CountAsync();

        _client.DefaultRequestHeaders.Authorization = null;

        var response = await _client.PostAsync($"/api/sales/{targetSale.Id}/void", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var targetSaleAfter = await context.Sales.AsNoTracking().SingleAsync(s => s.Id == targetSale.Id);
        Assert.Equal(targetSaleStatusBefore, targetSaleAfter.Status);
        foreach (var item in targetSale.Items)
        {
            var stockEntry = stockBefore.Single(si => si.ProductId == item.ProductId);
            var currentStock = await context.StoreInventories
                .Where(si => si.StoreId == targetSale.StoreId && si.ProductId == item.ProductId)
                .Select(si => si.Stock)
                .SingleAsync();
            Assert.Equal(stockEntry.Stock, currentStock);
        }
        Assert.Equal(stockMovementsBefore, await context.StockMovements.CountAsync());

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task VoidSale_WithCashierToken_Returns403()
    {
        var response = await _client.PostAsync("/api/sales/00000000-0000-0000-0000-000000000001/void", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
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
    public async Task GetSales_WithUserWithoutStore_Returns403()
    {
        var username = $"manager-no-store-{Guid.NewGuid():N}";
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

            await context.Users.AddAsync(new User
            {
                Id = Guid.NewGuid(),
                Username = username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
                FullName = "Manager Without Store",
                Role = UserRole.Manager,
                StoreId = null,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
        }

        using var noStoreClient = _factory.CreateClient();
        var loginResponse = await noStoreClient.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = username,
            Password = "Manager123!"
        });

        loginResponse.EnsureSuccessStatusCode();

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(login);
        Assert.False(string.IsNullOrWhiteSpace(login.AccessToken));

        noStoreClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        var response = await noStoreClient.GetAsync("/api/sales");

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
    public async Task GetSaleById_WithManagerToken_Returns200_WithCorrectSaleData()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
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
        });

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var createdSale = await createResponse.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(createdSale);

        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/sales/{createdSale.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(sale);
        Assert.Equal(createdSale.Id, sale.Id);
        Assert.Equal(createdSale.ExternalId, sale.ExternalId);
        Assert.Equal(createdSale.ReceiptNumber, sale.ReceiptNumber);
        Assert.Equal(createdSale.Total, sale.Total);
        Assert.Single(sale.Items);
        Assert.Equal(UnitProductId, sale.Items[0].ProductId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetSaleById_WhenSaleBelongsToDifferentStore_Returns404()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var now = DateTime.UtcNow;
        var otherStoreId = Guid.NewGuid();

        if (!await context.Stores.AnyAsync(s => s.Id == otherStoreId))
        {
            await context.Stores.AddAsync(new Store
            {
                Id = otherStoreId,
                Name = "Other Sales Store",
                Address = "456 Other St",
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        var otherSale = new Sale
        {
            Id = Guid.NewGuid(),
            ExternalId = Guid.NewGuid(),
            ReceiptNumber = "T999-2026",
            CashierId = CashierUserId,
            StoreId = otherStoreId,
            SubTotal = 3.99m,
            TaxTotal = 0.40m,
            Total = 4.39m,
            CashTendered = 5m,
            ChangeGiven = 0.61m,
            Status = SaleStatus.Completed,
            CreatedAt = now,
            Items = []
        };

        await context.Sales.AddAsync(otherSale);
        await context.SaveChangesAsync();

        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/sales/{otherSale.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetSaleById_WhenSaleDoesNotExist_Returns404()
    {
        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/sales/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetSaleById_WithoutValidAuthToken_Returns401()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var response = await _client.GetAsync($"/api/sales/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetSaleByExternalId_WithManagerToken_Returns200_WithCorrectSaleData()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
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
        });

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var createdSale = await createResponse.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(createdSale);

        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/sales/by-external-id/{createdSale.ExternalId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(sale);
        Assert.Equal(createdSale.Id, sale.Id);
        Assert.Equal(createdSale.ExternalId, sale.ExternalId);
        Assert.Equal(createdSale.ReceiptNumber, sale.ReceiptNumber);
        Assert.Equal(createdSale.Total, sale.Total);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetSaleByExternalId_WithoutAuth_Returns401()
    {
        using var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync($"/api/sales/by-external-id/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetSaleByExternalId_WithUserWithoutStore_Returns403()
    {
        var username = $"manager-no-store-{Guid.NewGuid():N}";
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

            await context.Users.AddAsync(new User
            {
                Id = Guid.NewGuid(),
                Username = username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
                FullName = "Manager Without Store",
                Role = UserRole.Manager,
                StoreId = null,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
        }

        using var noStoreClient = _factory.CreateClient();
        var loginResponse = await noStoreClient.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = username,
            Password = "Manager123!"
        });

        loginResponse.EnsureSuccessStatusCode();

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(login);
        Assert.False(string.IsNullOrWhiteSpace(login.AccessToken));

        noStoreClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        var response = await noStoreClient.GetAsync($"/api/sales/by-external-id/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetSaleByExternalId_WhenExternalIdNotFound_Returns404()
    {
        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/sales/by-external-id/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetSaleByExternalId_WhenSaleBelongsToDifferentStore_Returns404()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var now = DateTime.UtcNow;
        var otherStoreId = Guid.NewGuid();

        if (!await context.Stores.AnyAsync(s => s.Id == otherStoreId))
        {
            await context.Stores.AddAsync(new Store
            {
                Id = otherStoreId,
                Name = "ExternalId Other Store",
                Address = "789 Other Ave",
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        var otherExternalId = Guid.NewGuid();
        await context.Sales.AddAsync(new Sale
        {
            Id = Guid.NewGuid(),
            ExternalId = otherExternalId,
            ReceiptNumber = "T998-2026",
            CashierId = CashierUserId,
            StoreId = otherStoreId,
            SubTotal = 3.99m,
            TaxTotal = 0.40m,
            Total = 4.39m,
            CashTendered = 5m,
            ChangeGiven = 0.61m,
            Status = SaleStatus.Completed,
            CreatedAt = now,
            Items = []
        });
        await context.SaveChangesAsync();

        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/sales/by-external-id/{otherExternalId}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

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

    [Fact]
    public async Task GetSales_WithDateRange_IncludesSalesCreatedThatDay()
    {
        var createRequest = new CreateSaleRequest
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

        var createResponse = await _client.PostAsJsonAsync("/api/sales", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var createdSale = await createResponse.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(createdSale);

        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var saleDate = createdSale.CreatedAt.Date;
        var fromDate = saleDate.AddDays(-30).ToString("yyyy-MM-dd");
        var toDate = saleDate.ToString("yyyy-MM-dd");

        var response = await _client.GetAsync($"/api/sales?fromDate={fromDate}&toDate={toDate}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        var filteredReceipts = string.Join(", ",
            result.GetProperty("items").EnumerateArray()
                .Select(i => i.GetProperty("receiptNumber").GetString()));

        Assert.Contains(createdSale.ReceiptNumber, filteredReceipts);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetSales_WithUnspecifiedKindDates_DoesNotThrow()
    {
        var token = await GetManagerToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var fromDate = DateTime.UtcNow.AddDays(-30).ToString("yyyy-MM-ddTHH:mm:ss.fffffff");
        var toDate = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffffff");

        var response = await _client.GetAsync($"/api/sales?fromDate={fromDate}&toDate={toDate}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(result.GetProperty("totalCount").GetInt32() >= 0);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    [Fact]
    public async Task GetReceiptPdf_WhenSaleFound_ReturnsPdf()
    {
        var createRequest = new CreateSaleRequest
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

        var createResponse = await _client.PostAsJsonAsync("/api/sales", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var createdSale = await createResponse.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(createdSale);

        var response = await _client.GetAsync($"/api/sales/{createdSale.Id}/receipt");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        var pdfBytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(pdfBytes.Length > 0);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdfBytes[..5]));
    }

    [Fact]
    public async Task GetReceiptPdf_WhenSaleNotFound_Returns404()
    {
        var response = await _client.GetAsync($"/api/sales/{Guid.NewGuid()}/receipt");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetReceiptPdf_WithoutAuth_Returns401()
    {
        using var anonymousClient = _factory.CreateClient();
        var response = await anonymousClient.GetAsync($"/api/sales/{Guid.NewGuid()}/receipt");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetReceiptPdf_WhenSaleBelongsToDifferentStore_Returns404()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var now = DateTime.UtcNow;
        var otherStoreId = Guid.NewGuid();

        if (!await context.Stores.AnyAsync(s => s.Id == otherStoreId))
        {
            await context.Stores.AddAsync(new Store
            {
                Id = otherStoreId,
                Name = "Receipt Other Store",
                Address = "321 Other Blvd",
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        var otherSale = new Sale
        {
            Id = Guid.NewGuid(),
            ExternalId = Guid.NewGuid(),
            ReceiptNumber = "T997-2026",
            CashierId = CashierUserId,
            StoreId = otherStoreId,
            SubTotal = 3.99m,
            TaxTotal = 0.40m,
            Total = 4.39m,
            CashTendered = 5m,
            ChangeGiven = 0.61m,
            Status = SaleStatus.Completed,
            CreatedAt = now,
            Items = []
        };

        await context.Sales.AddAsync(otherSale);
        await context.SaveChangesAsync();

        var response = await _client.GetAsync($"/api/sales/{otherSale.Id}/receipt");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetReceiptPdf_WithUserWithoutStore_Returns403()
    {
        var username = $"cashier-no-store-{Guid.NewGuid():N}";
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            await context.Users.AddAsync(new User
            {
                Id = Guid.NewGuid(),
                Username = username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
                FullName = "Cashier Without Store",
                Role = UserRole.Cashier,
                StoreId = null,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }

        using var noStoreClient = _factory.CreateClient();
        var loginResponse = await noStoreClient.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = username,
            Password = "Test123!"
        });
        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(login);
        noStoreClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        var response = await noStoreClient.GetAsync($"/api/sales/{Guid.NewGuid()}/receipt");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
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
