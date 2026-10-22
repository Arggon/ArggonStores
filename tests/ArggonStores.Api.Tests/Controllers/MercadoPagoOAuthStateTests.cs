using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using ArggonStores.Application.MercadoPago;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.MercadoPago;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using ErrorOr;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Moq;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Security #724: the anonymous MercadoPago OAuth callback must only accept a
/// state it issued itself to a Manager of the store — random, single-use, expiring.
/// The raw store id that dev used as <c>state</c> must be rejected.
/// </summary>
public class MercadoPagoOAuthStateTests : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoOAuthStateTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("7a240000-0000-0000-0000-000000000001");
    private static readonly Guid OtherStoreId = Guid.Parse("7a240000-0000-0000-0000-000000000002");
    private static readonly Guid ManagerId = Guid.Parse("7a240000-0000-0000-0000-0000000000a1");
    private static readonly Guid DisabledManagerId = Guid.Parse("7a240000-0000-0000-0000-0000000000a2");

    private const string CallbackPath = "/api/stores/settings/mercadopago/oauth/callback";

    private readonly PostgreSqlDatabaseFixture<MercadoPagoOAuthStateTests> _fixture;
    private readonly Mock<IMercadoPagoOAuthService> _oauthService = new();
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;
    private string? _capturedState;

    public MercadoPagoOAuthStateTests(PostgreSqlDatabaseFixture<MercadoPagoOAuthStateTests> fixture)
    {
        _fixture = fixture;
        _oauthService
            .Setup(s => s.GetAuthorizationUrlAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, string, CancellationToken>((_, state, _) => _capturedState = state)
            .ReturnsAsync((Guid _, string state, CancellationToken _) =>
                (ErrorOr<MercadoPagoOAuthAuthorizationUrlDto>)new MercadoPagoOAuthAuthorizationUrlDto
                {
                    AuthorizationUrl = $"https://auth.mercadopago.com/authorization?state={Uri.EscapeDataString(state)}"
                });
        _oauthService
            .Setup(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success);

        _factory = new IntegrationTestFactory(fixture.ConnectionString).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IMercadoPagoOAuthService>();
                services.AddScoped(_ => _oauthService.Object);
            }));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "OAuth State Store", "Calle 1", "oauth-state-store")
            .WithStore(OtherStoreId, "OAuth Victim Store", "Calle 2", "oauth-victim-store")
            .WithUser(ManagerId, "oauth-manager", "Test123!", "OAuth Manager", UserRole.Manager, StoreId)
            .WithUser(DisabledManagerId, "oauth-manager-off", "Test123!", "OAuth Manager Off", UserRole.Manager, StoreId, isActive: false)
            .SaveAsync(_fixture.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Authorize_IssuesOpaqueStateBoundToManagerAndStore()
    {
        var state = await AuthorizeAsync();

        Assert.False(Guid.TryParse(state, out _));
        Assert.DoesNotContain(StoreId.ToString(), state, StringComparison.OrdinalIgnoreCase);

        await using var context = _fixture.CreateContext();
        var row = await context.MercadoPagoOAuthStates.SingleAsync();
        Assert.Equal(StoreId, row.StoreId);
        Assert.Equal(ManagerId, row.UserId);
        Assert.Null(row.ConsumedAt);
        Assert.NotEqual(state, row.StateHash);
        Assert.InRange(row.ExpiresAt - row.CreatedAt, TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task Callback_WithIssuedState_LinksThatStoreOnce_AndReplayIsRejected()
    {
        var state = await AuthorizeAsync();

        var first = await _client.GetAsync($"{CallbackPath}?state={Uri.EscapeDataString(state)}&code=code-1");
        AssertRedirect(first, "success");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(StoreId, "code-1", It.IsAny<CancellationToken>()), Times.Once);

        var replay = await _client.GetAsync($"{CallbackPath}?state={Uri.EscapeDataString(state)}&code=attacker-code");
        AssertRedirect(replay, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), "attacker-code", It.IsAny<CancellationToken>()), Times.Never);
    }

    // The exact #724 repro: state=<victim storeId> with an attacker's code.
    [Fact]
    public async Task Callback_WithRawStoreIdAsState_IsRejectedWithoutCodeExchange()
    {
        var response = await _client.GetAsync($"{CallbackPath}?state={OtherStoreId}&code=attacker-code");

        AssertRedirect(response, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-state")]
    public async Task Callback_WithMissingOrForgedState_IsRejected(string? state)
    {
        var url = state is null ? $"{CallbackPath}?code=c" : $"{CallbackPath}?state={state}&code=c";
        var response = await _client.GetAsync(url);

        AssertRedirect(response, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Callback_WithTamperedState_IsRejected()
    {
        var state = await AuthorizeAsync();
        var tampered = (state[0] == 'A' ? 'B' : 'A') + state[1..];

        var response = await _client.GetAsync($"{CallbackPath}?state={Uri.EscapeDataString(tampered)}&code=c");

        AssertRedirect(response, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Consume_AfterExpiry_ReturnsNull()
    {
        string state;
        using (var scope = _factory.Services.CreateScope())
        {
            var store = NewStore(scope, TimeSpan.Zero);
            state = await store.IssueAsync(StoreId, ManagerId);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var store = NewStore(scope, IMercadoPagoOAuthStateStore.Lifetime + TimeSpan.FromSeconds(1));
            Assert.Null(await store.ConsumeAsync(state));
        }
    }

    [Fact]
    public async Task Consume_WhenInitiatorIsNoLongerActiveManager_ReturnsNull()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>();
        var state = await store.IssueAsync(StoreId, DisabledManagerId);

        Assert.Null(await store.ConsumeAsync(state));
    }

    [Fact]
    public async Task Consume_Concurrently_GrantsExactlyOnce()
    {
        string state;
        using (var scope = _factory.Services.CreateScope())
        {
            state = await scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>().IssueAsync(StoreId, ManagerId);
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            using var scope = _factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>().ConsumeAsync(state);
        }));

        var grant = Assert.Single(results, r => r is not null);
        Assert.Equal(new MercadoPagoOAuthStateGrant(StoreId, ManagerId), grant);
    }

    private async Task<string> AuthorizeAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/stores/{StoreId}/settings/mercadopago/oauth/authorize");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ManagerToken());
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(_capturedState);
        return _capturedState!;
    }

    private static MercadoPagoOAuthStateStore NewStore(IServiceScope scope, TimeSpan offset) =>
        new(scope.ServiceProvider.GetRequiredService<PosDbContext>(), new ShiftedTimeProvider(offset));

    private static void AssertRedirect(HttpResponseMessage response, string outcome)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains($"oauth={outcome}", response.Headers.Location!.OriginalString);
    }

    private static string ManagerToken()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired"));
        var claims = new List<Claim>
        {
            new("UserId", ManagerId.ToString()),
            new("Username", "oauth-manager"),
            new(ClaimTypes.Role, "Manager"),
            new("StoreId", StoreId.ToString()),
            new(JwtRegisteredClaimNames.Sub, "oauth-manager"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class ShiftedTimeProvider(TimeSpan offset) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => TimeProvider.System.GetUtcNow() + offset;
    }
}
