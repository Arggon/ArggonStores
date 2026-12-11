using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;

namespace ArggonStores.Tests.Controllers;

public class NewStoreIsolationReproTests : IClassFixture<PostgreSqlDatabaseFixture<NewStoreIsolationReproTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<NewStoreIsolationReproTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public NewStoreIsolationReproTests(PostgreSqlDatabaseFixture<NewStoreIsolationReproTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString, IntegrationTestFactory.AgreementPublishedConfig));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        await _fixture.ResetDatabaseAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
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
            OwnerPassword = "ReproPass123!",
            Email = "store@example.com",
            Cuit = "20-12345678-6",
            AcceptTerms = true,
            AcceptDpa = true,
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
