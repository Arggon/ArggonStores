using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using ArggonStores.Api.Controllers;
using ArggonStores.Api.Filters;
using ArggonStores.Application.Common;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Enums;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Moq;

namespace ArggonStores.Tests.Controllers;

public class WithdrawalCapabilityGateTests : IClassFixture<PostgreSqlDatabaseFixture<WithdrawalCapabilityGateTests>>, IAsyncLifetime
{
    private const string Route = "/api/storefront/withdrawal-requests";
    private static readonly Guid StoreId = Guid.Parse("C0A00001-0000-4000-8000-000000000001");
    private static readonly Guid ManagerId = Guid.Parse("C0A00002-0000-4000-8000-000000000002");
    private static readonly Guid RequestId = Guid.Parse("C0A00003-0000-4000-8000-000000000003");
    private static readonly Mock<IWithdrawalService> Withdrawal = new();

    private readonly PostgreSqlDatabaseFixture<WithdrawalCapabilityGateTests> _fixture;

    public WithdrawalCapabilityGateTests(PostgreSqlDatabaseFixture<WithdrawalCapabilityGateTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "Withdrawal Gate Store", "1 Gate Ave", "withdrawal-gate")
            .WithUser(ManagerId, "withdrawal-manager", "Test123!", "Withdrawal Manager", UserRole.Manager, StoreId)
            .SaveAsync(_fixture.ConnectionString);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData("create", "anonymous", false, "valid")]
    [InlineData("create", "anonymous", false, "invalidJson")]
    [InlineData("create", "anonymous", false, "textPlain")]
    [InlineData("create", "anonymous", false, "absent")]
    [InlineData("getStatus", "anonymous", false, "valid")]
    [InlineData("listForStore", "store", false, "valid")]
    [InlineData("listForStore", "noStore", false, "valid")]
    [InlineData("listForStore", "store", true, "valid")]
    [InlineData("listForStore", "noStore", true, "valid")]
    [InlineData("accept", "store", false, "valid")]
    [InlineData("accept", "noStore", false, "valid")]
    [InlineData("accept", "store", true, "valid")]
    [InlineData("accept", "noStore", true, "valid")]
    [InlineData("reject", "store", false, "valid")]
    [InlineData("reject", "noStore", false, "valid")]
    [InlineData("reject", "store", true, "valid")]
    [InlineData("reject", "noStore", true, "valid")]
    [InlineData("reject", "store", false, "invalidJson")]
    [InlineData("reject", "store", false, "textPlain")]
    [InlineData("reject", "store", false, "absent")]
    [InlineData("markRefunded", "store", false, "valid")]
    [InlineData("markRefunded", "noStore", false, "valid")]
    [InlineData("markRefunded", "store", true, "valid")]
    [InlineData("markRefunded", "noStore", true, "valid")]
    [InlineData("markRefunded", "store", false, "invalidJson")]
    [InlineData("markRefunded", "store", false, "textPlain")]
    [InlineData("markRefunded", "store", false, "absent")]
    public async Task Disabled_channel_answers_not_found_whatever_the_token_the_headers_and_the_body(
        string action,
        string token,
        bool subscriptionsOn,
        string body)
    {
        using var client = Client(subscriptionsOn, token);
        using var request = Request(action, body);
        var serviceCallsBefore = Withdrawal.Invocations.Count;

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(serviceCallsBefore, Withdrawal.Invocations.Count);
    }

    [Fact]
    public void Every_gated_action_carries_the_capability_attribute_with_its_capability()
    {
        var capabilityOfController = new Dictionary<Type, Capability>
        {
            [typeof(WithdrawalController)] = Capability.WithdrawalRequests,
            [typeof(MarketplaceController)] = Capability.Marketplace
        };
        var gatedFederationActions = new HashSet<string>
        {
            nameof(FederationController.Register),
            nameof(FederationController.SyncCatalog),
            nameof(FederationController.GetMasterCatalog)
        };

        var actions = Factory(subscriptionsOn: false)
            .Services
            .GetRequiredService<EndpointDataSource>()
            .Endpoints
            .Select(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>())
            .OfType<ControllerActionDescriptor>()
            .ToList();

        foreach (var (controller, capability) in capabilityOfController)
        {
            var gatedActions = actions.Where(action => action.ControllerTypeInfo.AsType() == controller).ToList();

            Assert.NotEmpty(gatedActions);
            Assert.All(gatedActions, action => Assert.Equal(capability, GateOf(action).Capability));
        }

        foreach (var actionName in gatedFederationActions)
        {
            var action = Assert.Single(actions, candidate =>
                candidate.ControllerTypeInfo.AsType() == typeof(FederationController)
                && candidate.ActionName == actionName);

            Assert.Equal(Capability.Marketplace, GateOf(action).Capability);
        }
    }

    private static RequireCapabilityAttribute GateOf(ControllerActionDescriptor action) => Assert.Single(
        action.FilterDescriptors.Select(filter => filter.Filter).OfType<RequireCapabilityAttribute>());

    private IntegrationTestFactory Factory(bool subscriptionsOn) => _fixture.GetOrCreateFactory(
        subscriptionsOn ? "subscriptions-on" : "subscriptions-off",
        () => new IntegrationTestFactory(
            _fixture.ConnectionString,
            new Dictionary<string, string?>
            {
                ["Storefront:WithdrawalRequestsEnabled"] = "false",
                ["Billing:SubscriptionsEnabled"] = subscriptionsOn ? "true" : "false"
            },
            services =>
            {
                services.RemoveAll<IWithdrawalService>();
                services.AddSingleton(Withdrawal.Object);
            }));

    private HttpClient Client(bool subscriptionsOn, string token)
    {
        var client = Factory(subscriptionsOn).CreateClient();
        if (token != "anonymous")
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                GenerateTestToken(token == "store" ? StoreId : null, ManagerId, "Manager"));
        }

        return client;
    }

    private static HttpRequestMessage Request(string action, string body)
    {
        var request = new HttpRequestMessage(
            action is "getStatus" or "listForStore" ? HttpMethod.Get : HttpMethod.Post,
            action switch
            {
                "create" => Route,
                "getStatus" => $"{Route}/{RequestId}?claimCode=ABCD2345",
                "listForStore" => $"{Route}/merchant",
                "accept" => $"{Route}/merchant/{RequestId}/accept",
                "reject" => $"{Route}/merchant/{RequestId}/reject",
                "markRefunded" => $"{Route}/merchant/{RequestId}/refunded",
                _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown action.")
            });

        if (action is "create" or "reject" or "markRefunded")
        {
            request.Content = body switch
            {
                "valid" => Json(action switch
                {
                    "create" => $"{{\"orderId\":\"{RequestId}\",\"email\":\"buyer@example.com\"}}",
                    "reject" => "{\"reason\":\"Changed his mind\"}",
                    _ => "{}"
                }),
                "invalidJson" => Json("{not json"),
                "textPlain" => new StringContent("withdraw", Encoding.UTF8, "text/plain"),
                "absent" => null,
                _ => throw new ArgumentOutOfRangeException(nameof(body), body, "Unknown body.")
            };
        }

        return request;
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static string GenerateTestToken(Guid? storeId, Guid userId, string role)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired"));
        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"user-{userId:N}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"user-{userId:N}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (storeId is not null)
        {
            claims.Add(new Claim("StoreId", storeId.Value.ToString()));
        }

        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256)));
    }
}
