using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Auth;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using ErrorOr;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// HTTP-boundary regression tests (task-migrate-storescontroller-to-typed-result-errors):
/// the six StoresController endpoints that used to catch DomainValidationException and
/// echo ex.Message now surface only typed result errors mapped by ErrorHttpMapper,
/// keeping the previous status codes and business copy. No endpoint in this controller
/// echoes exception detail any more: an unexpected exception behind them falls to the
/// global exception handler's generic 500.
/// </summary>
public class StoresControllerTypedErrorTests
    : IClassFixture<PostgreSqlDatabaseFixture<StoresControllerTypedErrorTests>>
{
    private readonly PostgreSqlDatabaseFixture<StoresControllerTypedErrorTests> _fixture;

    private const string InternalDetail = "INTERNAL-CREATE-DETAIL-do-not-leak";

    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-bbbb-bbbb-bbbb-aaaaaaaaaaaa");
    private static readonly Guid StoreBId = Guid.Parse("bbbbbbbb-cccc-cccc-cccc-bbbbbbbbbbbb");
    private static readonly Guid CategoryId = Guid.Parse("cccccccc-dddd-dddd-dddd-cccccccccccc");
    private static readonly Guid ProductId = Guid.Parse("dddddddd-eeee-eeee-eeee-dddddddddddd");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public StoresControllerTypedErrorTests(
        PostgreSqlDatabaseFixture<StoresControllerTypedErrorTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Create_WhenDuplicateSubdomain_KeepsBusiness400Message()
    {
        await SeedAsync(context => SeedStoreAsync(context, StoreAId, "typederr-dup"));

        using var factory = new IntegrationTestFactory(_fixture.ConnectionString);
        using var client = factory.CreateClient();
        SetAuthorization(client, StoreAId);

        var response = await client.PostAsJsonAsync("/api/stores", new CreateStoreDto
        {
            Name = "Another Store",
            Address = "2 Other St",
            Subdomain = "typederr-dup",
            OwnerUsername = "typederr-owner",
            OwnerPassword = "TypedErrPass123!"
        }, JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("A store with this subdomain already exists.", body);
    }

    [Fact]
    public async Task Create_WhenServiceThrowsUnexpectedly_ReturnsGeneric500WithoutInternalDetail()
    {
        // #928: the caller's store must exist and be active for its token to authenticate.
        await SeedAsync(context => SeedStoreAsync(context, StoreAId, "typederr-thrower-home"));

        using var factory = new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.AddScoped<IStoreService>(_ => new ThrowingStoreService());
                });
            });
        using var client = factory.CreateClient();
        SetAuthorization(client, StoreAId);

        var response = await client.PostAsJsonAsync("/api/stores", new CreateStoreDto
        {
            Name = "Throwing Store",
            Address = "3 Throwing St",
            Subdomain = "typederr-throwing",
            OwnerUsername = "typederr-thrower",
            OwnerPassword = "TypedErrPass123!"
        }, JsonOptions);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Internal Server Error", body);
        Assert.DoesNotContain(InternalDetail, body);
        Assert.DoesNotContain("DomainValidation", body);
    }

    [Fact]
    public async Task Update_WhenStoreMissing_Returns404WithEmptyBody()
    {
        await SeedAsync(async context =>
        {
            await SeedStoreAsync(context, StoreAId, "typederr-vanish");
            var store = await context.Stores.SingleAsync(s => s.Id == StoreAId);
            context.Stores.Remove(store);
            await context.SaveChangesAsync();
        });

        using var factory = CreateFactoryIgnoringStoreActivity();
        using var client = factory.CreateClient();
        SetAuthorization(client, StoreAId);

        var response = await client.PutAsJsonAsync($"/api/stores/{StoreAId}", new UpdateStoreDto
        {
            Name = "Ghost Store"
        }, JsonOptions);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        // [ApiController] renders NotFound() as a ProblemDetails body — same shape as
        // before the migration.
        Assert.Contains("\"status\":404", body);
        Assert.Contains("Not Found", body);
    }

    [Fact]
    public async Task Update_WhenDuplicateSubdomain_KeepsBusiness400Message()
    {
        await SeedAsync(async context =>
        {
            await SeedStoreAsync(context, StoreAId, "typederr-update-a");
            await SeedStoreAsync(context, StoreBId, "typederr-update-b");
        });

        using var factory = new IntegrationTestFactory(_fixture.ConnectionString);
        using var client = factory.CreateClient();
        SetAuthorization(client, StoreAId);

        var response = await client.PutAsJsonAsync($"/api/stores/{StoreAId}", new UpdateStoreDto
        {
            Subdomain = "typederr-update-b"
        }, JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("A store with this subdomain already exists.", body);
    }

    [Fact]
    public async Task SelectProducts_WhenNoProductIds_KeepsBusiness400Message()
    {
        await SeedAsync(context => SeedStoreAsync(context, StoreAId, "typederr-select"));

        using var factory = new IntegrationTestFactory(_fixture.ConnectionString);
        using var client = factory.CreateClient();
        SetAuthorization(client, StoreAId);

        var response = await client.PostAsJsonAsync($"/api/stores/{StoreAId}/products",
            new SelectProductsRequest { ProductIds = [] }, JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("At least one product must be selected.", body);
    }

    [Fact]
    public async Task UpdateInventory_WhenProductNotLinked_KeepsBusiness400Message()
    {
        await SeedAsync(async context =>
        {
            await SeedStoreAsync(context, StoreAId, "typederr-inv");
            await SeedProductAsync(context);
        });

        using var factory = new IntegrationTestFactory(_fixture.ConnectionString);
        using var client = factory.CreateClient();
        SetAuthorization(client, StoreAId);

        var response = await client.PutAsJsonAsync($"/api/stores/{StoreAId}/inventory/{ProductId}",
            new UpdateInventoryDto { Stock = 5m, MinStock = 1 }, JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("Product is not linked to this store.", body);
    }

    [Fact]
    public async Task UpdateStoreProductPrice_WhenPriceInvalid_KeepsBusiness400Message()
    {
        await SeedAsync(context => SeedStoreAsync(context, StoreAId, "typederr-price"));

        using var factory = new IntegrationTestFactory(_fixture.ConnectionString);
        using var client = factory.CreateClient();
        SetAuthorization(client, StoreAId);

        var response = await client.PutAsJsonAsync($"/api/stores/{StoreAId}/products/{ProductId}/price",
            new UpdateStoreProductPriceRequest { Price = 0m }, JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("Price must be greater than zero.", body);
    }

    [Fact]
    public async Task GetProducts_WhenStoreMissing_KeepsBusiness400Message()
    {
        await SeedAsync(async context =>
        {
            await SeedStoreAsync(context, StoreAId, "typederr-getproducts");
            var store = await context.Stores.SingleAsync(s => s.Id == StoreAId);
            context.Stores.Remove(store);
            await context.SaveChangesAsync();
        });

        using var factory = CreateFactoryIgnoringStoreActivity();
        using var client = factory.CreateClient();
        SetAuthorization(client, StoreAId);

        var response = await client.GetAsync($"/api/stores/{StoreAId}/products");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("Store not found.", body);
    }

    // The "store vanished" tests exercise the controller's error mapping when the
    // caller's own store row is gone. Since #928 such a token fails authentication
    // (401) before reaching the controller, so these tests stub the store-activity
    // gate open; InactiveStoreAuthTests covers the gate itself.
    private WebApplicationFactory<Program> CreateFactoryIgnoringStoreActivity() =>
        new IntegrationTestFactory(_fixture.ConnectionString).WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.AddScoped<IStoreActivityChecker, AlwaysActiveStoreChecker>()));

    private sealed class AlwaysActiveStoreChecker : IStoreActivityChecker
    {
        public Task<bool> IsActiveAsync(Guid storeId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public void Invalidate(Guid storeId) { }
    }

    private async Task SeedAsync(Func<PosDbContext, Task> seed)
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await seed(context);
    }

    private static async Task SeedStoreAsync(PosDbContext context, Guid storeId, string subdomain)
    {
        await context.Stores.AddAsync(new Store(
            storeId, "Typed Error Store", "1 Typed St",
            null, null, null, null, null, null, subdomain, DateTime.UtcNow));
        await context.SaveChangesAsync();
    }

    private static async Task SeedProductAsync(PosDbContext context)
    {
        await context.Categories.AddAsync(new Category { Id = CategoryId, Name = "Typed Error Category" });
        await context.Products.AddAsync(new Product(
            ProductId, $"barcode-{ProductId:N}", "Typed Error Product", null,
            UnitType.Unit, 0.21m, CategoryId, DateTime.UtcNow));
        await context.SaveChangesAsync();
    }

    private static void SetAuthorization(HttpClient client, Guid storeId)
    {
        var token = GenerateTestToken(Guid.NewGuid(), "Manager", storeId, "Manager Typed");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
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

    /// <summary>
    /// Replaces IStoreService with a stub whose CreateAsync throws an
    /// internal-looking message, simulating a future uncurated throw behind the
    /// endpoint — the controller must not echo it.
    /// </summary>
    private sealed class ThrowingStoreService : IStoreService
    {
        public Task<StoreSummaryDto?> GetSummaryByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<List<StoreSummaryDto>> GetActiveStoresAsync(CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<StoreDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<StoreDto?> GetBySubdomainAsync(string subdomain, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<ErrorOr<StoreDto>> CreateAsync(CreateStoreDto request, CancellationToken cancellationToken = default)
            => throw new DomainValidationException(InternalDetail);

        public Task<ErrorOr<RegisterStoreResponseDto>> RegisterAsync(CreateStoreDto request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<ErrorOr<StoreDto>> UpdateAsync(Guid id, UpdateStoreDto request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
