using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class NewStoreIsolationReproTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public NewStoreIsolationReproTests()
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
                    var dbName = $"NewStoreIsolationRepro_{Guid.NewGuid()}";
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
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task RegisterLogin_NewStore_EndpointsAreEmpty()
    {
        var registerRequest = new CreateStoreDto
        {
            Name = "Repro Store",
            Address = "Repro St 123",
            Subdomain = "reprostore",
            OwnerUsername = "reproowner",
            OwnerPassword = "ReproPass123!"
        };

        var registerResponse = await _client.PostAsJsonAsync("/api/stores/register", registerRequest);
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = "reproowner",
            Password = "ReproPass123!"
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(login);
        Assert.NotNull(login!.User.StoreId);

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", login.AccessToken);

        var productsResponse = await _client.GetAsync("/api/products");
        Assert.Equal(HttpStatusCode.OK, productsResponse.StatusCode);
        var products = await productsResponse.Content.ReadFromJsonAsync<PaginatedResponse<ProductDto>>(JsonOptions);
        Assert.NotNull(products);
        Assert.Equal(0, products!.TotalCount);
        Assert.Empty(products.Items);

        var inventoryResponse = await _client.GetAsync($"/api/stores/{login.User.StoreId}/inventory");
        Assert.Equal(HttpStatusCode.OK, inventoryResponse.StatusCode);
        var inventory = await inventoryResponse.Content.ReadFromJsonAsync<List<InventoryDto>>(JsonOptions);
        Assert.NotNull(inventory);
        Assert.Empty(inventory!);

        var statsResponse = await _client.GetAsync("/api/dashboard/stats");
        Assert.Equal(HttpStatusCode.OK, statsResponse.StatusCode);
        var statsJson = await statsResponse.Content.ReadAsStringAsync();
        Assert.Contains("\"totalSkuCount\":0", statsJson);
        Assert.Contains("\"lowStockCount\":0", statsJson);
        Assert.Contains("\"outOfStockCount\":0", statsJson);
    }
}
