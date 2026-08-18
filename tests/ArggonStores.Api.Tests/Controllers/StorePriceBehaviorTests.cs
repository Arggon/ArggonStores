using System.IdentityModel.Tokens.Jwt;
using ArggonStores.Shared.Products;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Sales;
using ArggonStores.Shared.Store;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class StorePriceBehaviorTests : IAsyncLifetime
{
    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid StoreBId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid ManagerAUserId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111111");
    private static readonly Guid ManagerBUserId = Guid.Parse("22222222-bbbb-bbbb-bbbb-222222222222");
    private static readonly Guid CategoryId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid SharedProductId = Guid.Parse("44444444-aaaa-aaaa-aaaa-444444444444");
    private static readonly Guid NoPriceRowProductId = Guid.Parse("55555555-aaaa-aaaa-aaaa-555555555555");
    private static readonly Guid ZeroPriceProductId = Guid.Parse("55555555-bbbb-bbbb-bbbb-555555555555");
    private static readonly Guid MixedPriceProductId = Guid.Parse("55555555-cccc-cccc-cccc-555555555555");
    private static readonly Guid SelectOnlyProductId = Guid.Parse("55555555-dddd-dddd-dddd-555555555555");

    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public StorePriceBehaviorTests()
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
                    var dbName = $"StorePriceBehaviorDb_{Guid.NewGuid()}";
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
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task PostSale_ProductLinkedWithoutPriceRow_Returns400AndNoSalePersisted()
    {
        SetAuthorization(ManagerAUserId);

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 100m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = NoPriceRowProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("no price configured for this store", body, StringComparison.OrdinalIgnoreCase);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.Equal(0, await context.Sales.CountAsync());
        Assert.Equal(0, await context.SaleItems.CountAsync());
    }

    [Fact]
    public async Task PostSale_ProductWithZeroStorePrice_Returns400AndNoSalePersisted()
    {
        SetAuthorization(ManagerAUserId);

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 100m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ZeroPriceProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("no price configured for this store", body, StringComparison.OrdinalIgnoreCase);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.Equal(0, await context.Sales.CountAsync());
        Assert.Equal(0, await context.SaleItems.CountAsync());
    }

    [Fact]
    public async Task PostSale_StoreAChargesOwnStorePrice_NotStoreBPrice()
    {
        SetAuthorization(ManagerAUserId);

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 100m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = SharedProductId,
                    Quantity = 2m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(sale);
        var item = sale!.Items.Single();
        Assert.Equal(10.00m, item.UnitPrice);
        Assert.Equal(20.00m, item.LineTotal);
        Assert.NotEqual(15.00m, item.UnitPrice);
        Assert.Equal(20.00m, sale.SubTotal);
    }

    [Fact]
    public async Task PostSale_StoreBChargesOwnStorePrice_NotStoreAPrice()
    {
        SetAuthorization(ManagerBUserId);

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 100m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = SharedProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(sale);
        var item = sale!.Items.Single();
        Assert.Equal(15.00m, item.UnitPrice);
        Assert.Equal(15.00m, item.LineTotal);
        Assert.NotEqual(10.00m, item.UnitPrice);
        Assert.Equal(15.00m, sale.SubTotal);
    }

    [Fact]
    public async Task CreateProduct_SetsCallersStorePrice()
    {
        SetAuthorization(ManagerAUserId);

        var createResponse = await _client.PostAsJsonAsync("/api/products", new CreateProductRequest
        {
            Barcode = "SPO-CREATE-001",
            Name = "Created Priced Product",
            Price = 7.50m,
            UnitType = "Unit",
            TaxRate = 0.10m,
            CategoryId = CategoryId
        });

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var created = await createResponse.Content.ReadFromJsonAsync<ProductDetailDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal(7.50m, created!.Price);

        var getResponse = await _client.GetAsync($"/api/products/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var fetched = await getResponse.Content.ReadFromJsonAsync<ProductDetailDto>(JsonOptions);
        Assert.NotNull(fetched);
        Assert.Equal(7.50m, fetched!.Price);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var priceRows = await context.StoreProductPrices
            .Where(sp => sp.ProductId == created.Id)
            .ToListAsync();
        Assert.Single(priceRows);
        Assert.Equal(StoreAId, priceRows[0].StoreId);
        Assert.Equal(7.50m, priceRows[0].Price);
    }

    [Fact]
    public async Task UpdateProduct_UpdatesCallersStorePrice_OtherStoreUnchanged_AndRecordsHistory()
    {
        SetAuthorization(ManagerAUserId);

        var updateResponse = await _client.PutAsJsonAsync($"/api/products/{SharedProductId}", new UpdateProductRequest
        {
            Barcode = "9000000000001",
            Name = "Shared Product",
            Price = 12.00m,
            UnitType = "Unit",
            TaxRate = 0.10m,
            CategoryId = CategoryId
        });

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updated = await updateResponse.Content.ReadFromJsonAsync<ProductDetailDto>(JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal(12.00m, updated!.Price);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var storeAPrice = await context.StoreProductPrices.SingleAsync(sp =>
            sp.StoreId == StoreAId && sp.ProductId == SharedProductId);
        Assert.Equal(12.00m, storeAPrice.Price);

        var storeBPrice = await context.StoreProductPrices.SingleAsync(sp =>
            sp.StoreId == StoreBId && sp.ProductId == SharedProductId);
        Assert.Equal(15.00m, storeBPrice.Price);

        Assert.True(await context.ProductPriceHistories.AnyAsync(h =>
            h.ProductId == SharedProductId && h.Price == 12.00m));

        SetAuthorization(ManagerBUserId);
        var storeBView = await _client.GetAsync($"/api/products/{SharedProductId}");
        Assert.Equal(HttpStatusCode.OK, storeBView.StatusCode);
        var storeBFetched = await storeBView.Content.ReadFromJsonAsync<ProductDetailDto>(JsonOptions);
        Assert.NotNull(storeBFetched);
        Assert.Equal(15.00m, storeBFetched!.Price);
    }

    [Fact]
    public async Task SelectThenPrice_ZeroPriceBlocksSale_UntilPriceIsSet()
    {
        SetAuthorization(ManagerAUserId);

        var selectResponse = await _client.PostAsJsonAsync(
            $"/api/stores/{StoreAId}/products",
            new SelectProductsRequest { ProductIds = [SelectOnlyProductId] });
        Assert.Equal(HttpStatusCode.OK, selectResponse.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var priceRow = await context.StoreProductPrices.SingleAsync(sp =>
                sp.StoreId == StoreAId && sp.ProductId == SelectOnlyProductId);
            Assert.Equal(0m, priceRow.Price);
        }

        var stockResponse = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreAId}/inventory/{SelectOnlyProductId}",
            new UpdateInventoryDto { Stock = 10, MinStock = 1 });
        Assert.Equal(HttpStatusCode.OK, stockResponse.StatusCode);

        var blockedSale = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 100m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = SelectOnlyProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.BadRequest, blockedSale.StatusCode);
        var blockedBody = await blockedSale.Content.ReadAsStringAsync();
        Assert.Contains("no price configured for this store", blockedBody, StringComparison.OrdinalIgnoreCase);

        var priceResponse = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreAId}/products/{SelectOnlyProductId}/price",
            new UpdateStoreProductPriceRequest { Price = 9.50m });
        Assert.Equal(HttpStatusCode.OK, priceResponse.StatusCode);

        var saleResponse = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 100m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = SelectOnlyProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.Created, saleResponse.StatusCode);

        var sale = await saleResponse.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(sale);
        var item = sale!.Items.Single();
        Assert.Equal(9.50m, item.UnitPrice);
        Assert.Equal(9.50m, item.LineTotal);
    }

    [Fact]
    public async Task StorefrontListing_ExcludesProductsWithoutPositivePrice()
    {
        var response = await _client.GetAsync("/api/storefront/products?subdomain=store-a");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<StorefrontProductDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(2, result!.TotalCount);
        Assert.Contains(result.Items, p => p.Id == SharedProductId);
        Assert.Contains(result.Items, p => p.Id == MixedPriceProductId);
        Assert.DoesNotContain(result.Items, p => p.Id == ZeroPriceProductId);
        Assert.DoesNotContain(result.Items, p => p.Id == NoPriceRowProductId);
    }

    [Fact]
    public async Task StorefrontDetail_PricedProduct_Returns200WithStorePrice()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{SharedProductId}?subdomain=store-a");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var product = await response.Content.ReadFromJsonAsync<StorefrontProductDto>(JsonOptions);
        Assert.NotNull(product);
        Assert.Equal(10.00m, product!.Price);
    }

    [Fact]
    public async Task StorefrontDetail_ProductWithoutPositivePrice_Returns404()
    {
        var noPriceRowResponse = await _client.GetAsync($"/api/storefront/products/{NoPriceRowProductId}?subdomain=store-a");
        Assert.Equal(HttpStatusCode.NotFound, noPriceRowResponse.StatusCode);

        var zeroPriceResponse = await _client.GetAsync($"/api/storefront/products/{ZeroPriceProductId}?subdomain=store-a");
        Assert.Equal(HttpStatusCode.NotFound, zeroPriceResponse.StatusCode);
    }

    [Fact]
    public async Task UpdateOrderStatus_ToPaid_ProductWithZeroStorePrice_Returns400AndNothingPersists()
    {
        var cartId = Guid.NewGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var now = DateTime.UtcNow;
            await context.EcommerceCarts.AddAsync(new EcommerceCart(cartId, StoreAId, now, "buyer@example.com", 5.00m, 0.50m, 5.50m, now)
            {
                Items =
                [
                    new EcommerceCartItem(Guid.NewGuid(), ZeroPriceProductId, "Zero Priced Product", "9000000000003", 5.00m, 1m, 0.10m, 5.00m, 0.50m, 5.50m)
                ]
            });
            await context.SaveChangesAsync();
        }

        var createResponse = await _client.PostAsJsonAsync("/api/storefront/orders?subdomain=store-a", new CreateOrderRequest
        {
            CartId = cartId,
            CustomerName = "Zero Price Buyer",
            CustomerEmail = "buyer@example.com",
            FulfillmentMethod = "Pickup"
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var order = await createResponse.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(order);

        SetAuthorization(ManagerAUserId);
        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{order!.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        Assert.Equal(HttpStatusCode.BadRequest, updateResponse.StatusCode);
        var body = await updateResponse.Content.ReadAsStringAsync();
        Assert.Contains("no price configured for this store", body, StringComparison.OrdinalIgnoreCase);

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.Equal(0, await db.Sales.CountAsync());
        Assert.Equal(0, await db.SaleItems.CountAsync());
        Assert.Equal(0, await db.StockMovements.CountAsync());
        var storedOrder = await db.EcommerceOrders.SingleAsync(o => o.Id == order.Id);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, storedOrder.Status);
    }

    [Fact]
    public async Task MarketplaceSearch_ProductsWithoutAnyPricedStore_NotReturned()
    {
        var zeroPriceResponse = await _client.GetAsync(
            $"/api/marketplace/search?query={Uri.EscapeDataString("Zero Priced")}");
        Assert.Equal(HttpStatusCode.OK, zeroPriceResponse.StatusCode);
        var zeroPriceResults = await zeroPriceResponse.Content.ReadFromJsonAsync<PaginatedResponse<SearchResult>>(JsonOptions);
        Assert.NotNull(zeroPriceResults);
        Assert.Empty(zeroPriceResults!.Items);

        var noPriceRowResponse = await _client.GetAsync(
            $"/api/marketplace/search?query={Uri.EscapeDataString("No Price Row")}");
        Assert.Equal(HttpStatusCode.OK, noPriceRowResponse.StatusCode);
        var noPriceRowResults = await noPriceRowResponse.Content.ReadFromJsonAsync<PaginatedResponse<SearchResult>>(JsonOptions);
        Assert.NotNull(noPriceRowResults);
        Assert.Empty(noPriceRowResults!.Items);
    }

    [Fact]
    public async Task MarketplaceSearch_StoreWithoutPrice_ExcludedFromResults()
    {
        var mixedResponse = await _client.GetAsync(
            $"/api/marketplace/search?query={Uri.EscapeDataString("Mixed Price")}");
        Assert.Equal(HttpStatusCode.OK, mixedResponse.StatusCode);

        var mixedResults = await mixedResponse.Content.ReadFromJsonAsync<PaginatedResponse<SearchResult>>(JsonOptions);
        Assert.NotNull(mixedResults);
        var mixed = Assert.Single(mixedResults!.Items);
        Assert.Equal(MixedPriceProductId, mixed.ProductId);
        Assert.Equal(10.00m, mixed.Price);
        var store = Assert.Single(mixed.Stores);
        Assert.Equal(StoreAId, store.StoreId);
        Assert.Equal(10.00m, store.Price);

        var sharedResponse = await _client.GetAsync(
            $"/api/marketplace/search?query={Uri.EscapeDataString("Shared Product")}");
        Assert.Equal(HttpStatusCode.OK, sharedResponse.StatusCode);

        var sharedResults = await sharedResponse.Content.ReadFromJsonAsync<PaginatedResponse<SearchResult>>(JsonOptions);
        Assert.NotNull(sharedResults);
        var shared = Assert.Single(sharedResults!.Items);
        Assert.Equal(SharedProductId, shared.ProductId);
        Assert.Equal(2, shared.Stores.Count);
        Assert.Equal(10.00m, shared.Stores.Single(s => s.StoreId == StoreAId).Price);
        Assert.Equal(15.00m, shared.Stores.Single(s => s.StoreId == StoreBId).Price);
    }

    private void SetAuthorization(Guid userId)
    {
        var storeId = userId == ManagerAUserId ? StoreAId : StoreBId;
        var fullName = userId == ManagerAUserId ? "Manager A" : "Manager B";
        var token = GenerateTestToken(userId, "Manager", storeId, fullName);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static string GenerateTestToken(Guid userId, string role, Guid? storeId = null, string? fullName = null)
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
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (storeId.HasValue)
            claims.Add(new Claim("StoreId", storeId.Value.ToString()));

        if (fullName is not null)
            claims.Add(new Claim("FullName", fullName));

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        if (await context.Stores.AnyAsync())
        {
            return;
        }

        var now = DateTime.UtcNow;

        var category = new Category
        {
            Id = CategoryId,
            Name = "Test Category"
        };

        var storeA = new Store(StoreAId, "Store A", "123 Store A Ave", null, null, null, null, null, null, "store-a", now);

        var storeB = new Store(StoreBId, "Store B", "456 Store B Blvd", null, null, null, null, null, null, "store-b", now);

        var managerA = new User
        {
            Id = ManagerAUserId,
            Username = "spo-manager-a",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager A",
            Role = UserRole.Manager,
            StoreId = StoreAId,
            IsActive = true,
            CreatedAt = now
        };

        var managerB = new User
        {
            Id = ManagerBUserId,
            Username = "spo-manager-b",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager B",
            Role = UserRole.Manager,
            StoreId = StoreBId,
            IsActive = true,
            CreatedAt = now
        };

        var sharedProduct = new Product(SharedProductId, "9000000000001", "Shared Product", null, UnitType.Unit, 0.10m, CategoryId, now, true);

        var noPriceRowProduct = new Product(NoPriceRowProductId, "9000000000002", "No Price Row Product", null, UnitType.Unit, 0.10m, CategoryId, now, true);

        var zeroPriceProduct = new Product(ZeroPriceProductId, "9000000000003", "Zero Priced Product", null, UnitType.Unit, 0.10m, CategoryId, now, true);

        var mixedPriceProduct = new Product(MixedPriceProductId, "9000000000004", "Mixed Price Product", null, UnitType.Unit, 0.10m, CategoryId, now, true);

        var selectOnlyProduct = new Product(SelectOnlyProductId, "9000000000005", "Select Only Product", null, UnitType.Unit, 0.10m, CategoryId, now, true);

        var sharedLinkA = new StoreProduct
        {
            Id = Guid.Parse("77777777-aaaa-aaaa-aaaa-777777777771"),
            StoreId = StoreAId,
            ProductId = SharedProductId,
            AddedAt = now,
            IsActive = true
        };

        var sharedLinkB = new StoreProduct
        {
            Id = Guid.Parse("77777777-bbbb-bbbb-bbbb-777777777771"),
            StoreId = StoreBId,
            ProductId = SharedProductId,
            AddedAt = now,
            IsActive = true
        };

        var noPriceRowLink = new StoreProduct
        {
            Id = Guid.Parse("77777777-aaaa-aaaa-aaaa-777777777772"),
            StoreId = StoreAId,
            ProductId = NoPriceRowProductId,
            AddedAt = now,
            IsActive = true
        };

        var zeroPriceLink = new StoreProduct
        {
            Id = Guid.Parse("77777777-aaaa-aaaa-aaaa-777777777773"),
            StoreId = StoreAId,
            ProductId = ZeroPriceProductId,
            AddedAt = now,
            IsActive = true
        };

        var mixedLinkA = new StoreProduct
        {
            Id = Guid.Parse("77777777-aaaa-aaaa-aaaa-777777777774"),
            StoreId = StoreAId,
            ProductId = MixedPriceProductId,
            AddedAt = now,
            IsActive = true
        };

        var mixedLinkB = new StoreProduct
        {
            Id = Guid.Parse("77777777-bbbb-bbbb-bbbb-777777777774"),
            StoreId = StoreBId,
            ProductId = MixedPriceProductId,
            AddedAt = now,
            IsActive = true
        };

        var inventorySharedA = new StoreInventory(Guid.Parse("79797979-aaaa-aaaa-aaaa-797979797771"), StoreAId, SharedProductId, 50m, 5, now);

        var inventorySharedB = new StoreInventory(Guid.Parse("79797979-bbbb-bbbb-bbbb-797979797771"), StoreBId, SharedProductId, 50m, 5, now);

        var inventoryNoPriceRow = new StoreInventory(Guid.Parse("79797979-aaaa-aaaa-aaaa-797979797772"), StoreAId, NoPriceRowProductId, 50m, 5, now);

        var inventoryZeroPrice = new StoreInventory(Guid.Parse("79797979-aaaa-aaaa-aaaa-797979797773"), StoreAId, ZeroPriceProductId, 50m, 5, now);

        var inventoryMixedA = new StoreInventory(Guid.Parse("79797979-aaaa-aaaa-aaaa-797979797774"), StoreAId, MixedPriceProductId, 50m, 5, now);

        var inventoryMixedB = new StoreInventory(Guid.Parse("79797979-bbbb-bbbb-bbbb-797979797774"), StoreBId, MixedPriceProductId, 50m, 5, now);

        var priceSharedA = new StoreProductPrice
        {
            Id = Guid.Parse("89898989-aaaa-aaaa-aaaa-898989898971"),
            StoreId = StoreAId,
            ProductId = SharedProductId,
            Price = 10.00m,
            UpdatedAt = now
        };

        var priceSharedB = new StoreProductPrice
        {
            Id = Guid.Parse("89898989-bbbb-bbbb-bbbb-898989898971"),
            StoreId = StoreBId,
            ProductId = SharedProductId,
            Price = 15.00m,
            UpdatedAt = now
        };

        var priceZero = new StoreProductPrice
        {
            Id = Guid.Parse("89898989-aaaa-aaaa-aaaa-898989898973"),
            StoreId = StoreAId,
            ProductId = ZeroPriceProductId,
            Price = 0m,
            UpdatedAt = now
        };

        var priceMixedA = new StoreProductPrice
        {
            Id = Guid.Parse("89898989-aaaa-aaaa-aaaa-898989898974"),
            StoreId = StoreAId,
            ProductId = MixedPriceProductId,
            Price = 10.00m,
            UpdatedAt = now
        };

        var priceMixedB = new StoreProductPrice
        {
            Id = Guid.Parse("89898989-bbbb-bbbb-bbbb-898989898974"),
            StoreId = StoreBId,
            ProductId = MixedPriceProductId,
            Price = 0m,
            UpdatedAt = now
        };

        await context.Categories.AddAsync(category);
        await context.Stores.AddRangeAsync(storeA, storeB);
        await context.Users.AddRangeAsync(managerA, managerB);
        await context.Products.AddRangeAsync(sharedProduct, noPriceRowProduct, zeroPriceProduct, mixedPriceProduct, selectOnlyProduct);
        await context.StoreProducts.AddRangeAsync(sharedLinkA, sharedLinkB, noPriceRowLink, zeroPriceLink, mixedLinkA, mixedLinkB);
        await context.StoreInventories.AddRangeAsync(inventorySharedA, inventorySharedB, inventoryNoPriceRow, inventoryZeroPrice, inventoryMixedA, inventoryMixedB);
        await context.StoreProductPrices.AddRangeAsync(priceSharedA, priceSharedB, priceZero, priceMixedA, priceMixedB);
        await context.SaveChangesAsync();

        await context.CashShifts.AddRangeAsync(
            new CashShift
            {
                Id = Guid.NewGuid(),
                StoreId = StoreAId,
                CashierId = ManagerAUserId,
                OpenedAt = now,
                OpeningBalance = 100m,
                ExpectedBalance = 100m,
                Status = CashShiftStatus.Open,
                Notes = "Seeded for tests"
            },
            new CashShift
            {
                Id = Guid.NewGuid(),
                StoreId = StoreBId,
                CashierId = ManagerBUserId,
                OpenedAt = now,
                OpeningBalance = 100m,
                ExpectedBalance = 100m,
                Status = CashShiftStatus.Open,
                Notes = "Seeded for tests"
            });
        await context.SaveChangesAsync();
    }
}
