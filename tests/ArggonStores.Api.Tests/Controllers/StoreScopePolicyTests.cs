using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Api.Auth;
using ArggonStores.Api.Controllers;
using ArggonStores.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class StoreScopePolicyTests : IClassFixture<PostgreSqlDatabaseFixture<StoreScopePolicyTests>>, IAsyncLifetime
{
    private const string WithdrawalsRoute = "/api/storefront/withdrawal-requests";
    private const string CategoriesRoute = "/api/categories";
    private const string NoClaim = "none";
    private const string UnparseableClaim = "not-a-guid";
    private const string OwnRoot = "C0B00005-0000-4000-8000-000000000005";
    private const string ForeignRoot = "C0B00007-0000-4000-8000-000000000007";
    private const string MissingCategory = "C0B00009-0000-4000-8000-000000000009";
    private static readonly Guid StoreId = Guid.Parse("C0B00001-0000-4000-8000-000000000001");
    private static readonly Guid ManagerId = Guid.Parse("C0B00002-0000-4000-8000-000000000002");
    private static readonly Guid RequestId = Guid.Parse("C0B00003-0000-4000-8000-000000000003");
    private static readonly Guid OtherStoreId = Guid.Parse("C0B00004-0000-4000-8000-000000000004");
    private static readonly Guid OwnRootCategoryId = Guid.Parse(OwnRoot);
    private static readonly Guid OwnChildCategoryId = Guid.Parse("C0B00006-0000-4000-8000-000000000006");
    private static readonly Guid ForeignRootCategoryId = Guid.Parse(ForeignRoot);
    private static readonly Guid ForeignChildCategoryId = Guid.Parse("C0B00008-0000-4000-8000-000000000008");

    private readonly PostgreSqlDatabaseFixture<StoreScopePolicyTests> _fixture;

    public StoreScopePolicyTests(PostgreSqlDatabaseFixture<StoreScopePolicyTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "Store Scope Store", "1 Scope Ave", "store-scope")
            .WithStore(OtherStoreId, "Other Scope Store", "2 Scope Ave", "other-scope")
            .WithUser(ManagerId, "scope-manager", "Test123!", "Scope Manager", UserRole.Manager, StoreId)
            .WithCategory(OwnRootCategoryId, "Own root", ownerStoreId: StoreId)
            .WithCategory(OwnChildCategoryId, "Own child", OwnRootCategoryId, StoreId)
            .WithCategory(ForeignRootCategoryId, "Foreign root", ownerStoreId: OtherStoreId)
            .WithCategory(ForeignChildCategoryId, "Foreign child", ForeignRootCategoryId, OtherStoreId)
            .SaveAsync(_fixture.ConnectionString);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public void Every_action_that_is_not_anonymous_selects_the_store_scope_policy()
    {
        var anonymousByController = new Dictionary<Type, string[]>
        {
            [typeof(WithdrawalController)] = [nameof(WithdrawalController.Create), nameof(WithdrawalController.GetStatus)],
            [typeof(CategoriesController)] = []
        };
        var actions = Factory(channelOn: true)
            .Services
            .GetRequiredService<EndpointDataSource>()
            .Endpoints
            .Select(endpoint => (Endpoint: endpoint, Action: endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()))
            .Where(item => item.Action is not null)
            .Select(item => (item.Endpoint, Action: item.Action!))
            .ToList();

        foreach (var (controller, anonymousActions) in anonymousByController)
        {
            var ofController = actions.Where(item => item.Action.ControllerTypeInfo.AsType() == controller).ToList();

            Assert.NotEmpty(ofController);
            Assert.Equal(
                anonymousActions.Order(),
                ofController.Where(item => IsAnonymous(item.Endpoint)).Select(item => item.Action.ActionName).Order());
            Assert.All(ofController.Where(item => !IsAnonymous(item.Endpoint)), item => Assert.Contains(
                item.Endpoint.Metadata.GetOrderedMetadata<AuthorizeAttribute>(),
                attribute => attribute.Policy == StaffAuthDefaults.StoreScopePolicy));
        }
    }

    [Theory]
    [InlineData("listForStore", true, "valid")]
    [InlineData("listForStore", false, "valid")]
    [InlineData("accept", true, "valid")]
    [InlineData("accept", false, "valid")]
    [InlineData("reject", true, "valid")]
    [InlineData("reject", false, "valid")]
    [InlineData("reject", true, "invalidJson")]
    [InlineData("markRefunded", true, "valid")]
    [InlineData("markRefunded", false, "valid")]
    [InlineData("markRefunded", true, "invalidJson")]
    public async Task Staff_token_with_no_store_claim_is_refused_whatever_the_channel_state_and_the_body(
        string action,
        bool channelOn,
        string body)
    {
        using var client = Client(channelOn, NoClaim);

        using var response = await client.SendAsync(WithdrawalRequest(action, body));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("listForStore")]
    [InlineData("accept")]
    [InlineData("reject")]
    [InlineData("markRefunded")]
    public async Task Staff_token_whose_store_claim_does_not_parse_is_refused_the_same_way(string action)
    {
        using var client = Client(channelOn: true, UnparseableClaim);

        using var response = await client.SendAsync(WithdrawalRequest(action, "valid"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Staff_token_with_a_store_claim_passes_the_policy()
    {
        using var client = Client(channelOn: true, StoreId.ToString());

        using var response = await client.GetAsync($"{WithdrawalsRoute}/merchant");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_request_to_a_merchant_action_is_still_asked_to_sign_in()
    {
        using var client = Factory(channelOn: true).CreateClient();

        using var response = await client.GetAsync($"{WithdrawalsRoute}/merchant");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("getCategories", NoClaim)]
    [InlineData("getCategoryById", ForeignRoot)]
    [InlineData("getCategoryById", MissingCategory)]
    public async Task Staff_token_with_no_store_claim_is_refused_by_the_category_reads(string action, string id)
    {
        using var client = Client(channelOn: true, NoClaim);

        using var response = await client.SendAsync(CategoryRequest(action, id, "absent"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("postCategory", NoClaim)]
    [InlineData("putCategory", OwnRoot)]
    public async Task Malformed_body_on_a_category_write_is_refused_before_model_binding(string action, string id)
    {
        using var client = Client(channelOn: true, NoClaim);

        using var response = await client.SendAsync(CategoryRequest(action, id, "invalidJson"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("postCategory", NoClaim)]
    [InlineData("putCategory", OwnRoot)]
    [InlineData("deleteCategory", OwnRoot)]
    public async Task Staff_token_with_no_store_claim_is_still_refused_by_the_category_writes(string action, string id)
    {
        using var client = Client(channelOn: true, NoClaim);

        using var response = await client.SendAsync(CategoryRequest(action, id, "valid"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Staff_token_with_a_store_claim_still_reads_the_rows_of_both_stores()
    {
        using var client = Client(channelOn: true, StoreId.ToString());

        using var response = await client.GetAsync(CategoriesRoute);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            new[] { OwnChildCategoryId, OwnRootCategoryId, ForeignChildCategoryId, ForeignRootCategoryId }.Order(),
            CategoryIds(await response.Content.ReadAsStringAsync()).Order());
    }

    [Fact]
    public async Task Staff_token_with_a_store_claim_still_creates_updates_and_deletes_its_categories()
    {
        using var client = Client(channelOn: true, StoreId.ToString());
        using var created = await client.PostAsync(CategoriesRoute, Json("{\"name\":\"Scoped category\"}"));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        using var updated = await client.PutAsync($"{CategoriesRoute}/{id}", Json("{\"name\":\"Renamed\"}"));
        using var deleted = await client.DeleteAsync($"{CategoriesRoute}/{id}");

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    private static IEnumerable<Guid> CategoryIds(string json) =>
        JsonDocument.Parse(json).RootElement.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToList();

    private IntegrationTestFactory Factory(bool channelOn) => _fixture.GetOrCreateFactory(
        channelOn ? "channel-on" : "channel-off",
        () => new IntegrationTestFactory(
            _fixture.ConnectionString,
            new Dictionary<string, string?>
            {
                ["Storefront:WithdrawalRequestsEnabled"] = channelOn ? "true" : "false"
            }));

    private HttpClient Client(bool channelOn, string storeClaim)
    {
        var client = Factory(channelOn).CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(storeClaim));
        return client;
    }

    private static bool IsAnonymous(Endpoint endpoint) => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;

    private static HttpRequestMessage WithdrawalRequest(string action, string body)
    {
        var request = new HttpRequestMessage(
            action == "listForStore" ? HttpMethod.Get : HttpMethod.Post,
            action switch
            {
                "listForStore" => $"{WithdrawalsRoute}/merchant",
                "accept" => $"{WithdrawalsRoute}/merchant/{RequestId}/accept",
                "reject" => $"{WithdrawalsRoute}/merchant/{RequestId}/reject",
                "markRefunded" => $"{WithdrawalsRoute}/merchant/{RequestId}/refunded",
                _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown action.")
            });

        request.Content = body switch
        {
            "valid" => Json(action == "reject" ? "{\"reason\":\"Changed his mind\"}" : "{}"),
            "invalidJson" => Json("{not json"),
            _ => throw new ArgumentOutOfRangeException(nameof(body), body, "Unknown body.")
        };

        return request;
    }

    private static HttpRequestMessage CategoryRequest(string action, string id, string body)
    {
        var request = new HttpRequestMessage(
            action switch
            {
                "getCategories" or "getCategoryById" => HttpMethod.Get,
                "postCategory" => HttpMethod.Post,
                "putCategory" => HttpMethod.Put,
                "deleteCategory" => HttpMethod.Delete,
                _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown action.")
            },
            action is "getCategories" or "postCategory" ? CategoriesRoute : $"{CategoriesRoute}/{id}");

        request.Content = body switch
        {
            "valid" => Json(action == "postCategory" ? "{\"name\":\"Scoped category\"}" : "{\"name\":\"Renamed\"}"),
            "invalidJson" => Json("{not json"),
            _ => null
        };

        return request;
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static string Token(string storeClaim)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired"));
        var claims = new List<Claim>
        {
            new("UserId", ManagerId.ToString()),
            new(ClaimTypes.Role, "Manager"),
            new(JwtRegisteredClaimNames.Sub, $"user-{ManagerId:N}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (storeClaim != NoClaim)
        {
            claims.Add(new Claim("StoreId", storeClaim));
        }

        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256)));
    }
}
