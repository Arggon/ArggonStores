using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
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
    private const string Route = "/api/storefront/withdrawal-requests";
    private const string NoClaim = "none";
    private const string UnparseableClaim = "not-a-guid";
    private static readonly Guid StoreId = Guid.Parse("C0B00001-0000-4000-8000-000000000001");
    private static readonly Guid ManagerId = Guid.Parse("C0B00002-0000-4000-8000-000000000002");
    private static readonly Guid RequestId = Guid.Parse("C0B00003-0000-4000-8000-000000000003");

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
            .WithUser(ManagerId, "scope-manager", "Test123!", "Scope Manager", UserRole.Manager, StoreId)
            .SaveAsync(_fixture.ConnectionString);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public void Every_action_that_is_not_anonymous_selects_the_store_scope_policy()
    {
        var endpoints = Factory(channelOn: true)
            .Services
            .GetRequiredService<EndpointDataSource>()
            .Endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is { } action
                && action.ControllerTypeInfo.AsType() == typeof(WithdrawalController))
            .ToList();

        var anonymous = endpoints.Where(IsAnonymous).Select(Name).Order().ToList();
        var guarded = endpoints.Where(endpoint => !IsAnonymous(endpoint)).ToList();

        Assert.Equal(new[] { nameof(WithdrawalController.Create), nameof(WithdrawalController.GetStatus) }, anonymous);
        Assert.Equal(
            new[]
            {
                nameof(WithdrawalController.Accept),
                nameof(WithdrawalController.ListForStore),
                nameof(WithdrawalController.MarkRefunded),
                nameof(WithdrawalController.Reject)
            },
            guarded.Select(Name).Order());
        Assert.All(guarded, endpoint => Assert.Contains(
            endpoint.Metadata.GetOrderedMetadata<AuthorizeAttribute>(),
            attribute => attribute.Policy == StaffAuthDefaults.StoreScopePolicy));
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

        using var response = await client.SendAsync(Request(action, body));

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

        using var response = await client.SendAsync(Request(action, "valid"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Staff_token_with_a_store_claim_passes_the_policy()
    {
        using var client = Client(channelOn: true, StoreId.ToString());

        using var response = await client.GetAsync($"{Route}/merchant");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_request_to_a_merchant_action_is_still_asked_to_sign_in()
    {
        using var client = Factory(channelOn: true).CreateClient();

        using var response = await client.GetAsync($"{Route}/merchant");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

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

    private static string Name(Endpoint endpoint) =>
        endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()!.ActionName;

    private static HttpRequestMessage Request(string action, string body)
    {
        var request = new HttpRequestMessage(
            action == "listForStore" ? HttpMethod.Get : HttpMethod.Post,
            action switch
            {
                "listForStore" => $"{Route}/merchant",
                "accept" => $"{Route}/merchant/{RequestId}/accept",
                "reject" => $"{Route}/merchant/{RequestId}/reject",
                "markRefunded" => $"{Route}/merchant/{RequestId}/refunded",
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
