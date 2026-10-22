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
    private const string NonceCookie = "__Host-mp_oauth_nonce";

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
        var (state, nonce) = await AuthorizeAsync();

        Assert.False(Guid.TryParse(state, out _));
        Assert.DoesNotContain(StoreId.ToString(), state, StringComparison.OrdinalIgnoreCase);

        await using var context = _fixture.CreateContext();
        var row = await context.MercadoPagoOAuthStates.SingleAsync();
        Assert.Equal(StoreId, row.StoreId);
        Assert.Equal(ManagerId, row.UserId);
        Assert.Null(row.ConsumedAt);
        Assert.NotEqual(state, row.StateHash);
        Assert.Equal(64, row.BrowserNonceHash.Length);
        Assert.NotEqual(nonce, row.BrowserNonceHash);
        Assert.NotEqual(row.StateHash, row.BrowserNonceHash);
        Assert.InRange(row.ExpiresAt - row.CreatedAt, TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task Authorize_SetsHostPrefixedNonceCookie_WithSecureFlags()
    {
        using var response = await SendAuthorizeAsync(StoreId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var setCookie = Assert.Single(SetCookieHeaders(response), h => h.StartsWith(NonceCookie + "=", StringComparison.Ordinal));
        var lower = setCookie.ToLowerInvariant();
        Assert.Contains("path=/", lower);
        Assert.Contains("secure", lower);
        Assert.Contains("httponly", lower);
        Assert.Contains("samesite=lax", lower);
        Assert.DoesNotContain("domain=", lower);
        // 32 random bytes, base64url without padding.
        Assert.Equal(43, CookieValue(setCookie).Length);
    }

    // Reviewer Medium: a Manager targeting another store gets 403 and no state row is created.
    [Fact]
    public async Task Authorize_ForAnotherStore_Returns403_AndCreatesNoState()
    {
        using var response = await SendAuthorizeAsync(OtherStoreId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain(SetCookieHeaders(response), h => h.StartsWith(NonceCookie + "=", StringComparison.Ordinal));
        await using var context = _fixture.CreateContext();
        Assert.False(await context.MercadoPagoOAuthStates.AnyAsync());
        _oauthService.Verify(s => s.GetAuthorizationUrlAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Authorize_Again_RevokesTheEarlierUnconsumedState()
    {
        var (first, firstNonce) = await AuthorizeAsync();
        await AuthorizeAsync();

        await using (var context = _fixture.CreateContext())
        {
            Assert.Equal(1, await context.MercadoPagoOAuthStates.CountAsync());
        }

        var response = await CallbackAsync(first, "code-old", firstNonce);
        AssertRedirect(response, "error");
        AssertNonceCookieCleared(response);
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Reviewer High / Security #724 login CSRF: the state link replayed in a browser that
    // does not hold the initiator's nonce cookie must not exchange the code.
    [Fact]
    public async Task Callback_WithoutNonceCookie_IsRejectedWithoutCodeExchange_AndStateIsBurned()
    {
        var (state, nonce) = await AuthorizeAsync();

        var response = await CallbackAsync(state, "victim-code", cookie: null);
        AssertRedirect(response, "error");
        AssertNonceCookieCleared(response);

        // The state is burned: the right cookie afterwards does not resurrect it.
        var retry = await CallbackAsync(state, "code-1", nonce);
        AssertRedirect(retry, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Callback_WithWrongNonceCookie_IsRejectedWithoutCodeExchange()
    {
        var (state, nonce) = await AuthorizeAsync();
        var wrong = (nonce[0] == 'A' ? 'B' : 'A') + nonce[1..];

        var response = await CallbackAsync(state, "victim-code", wrong);

        AssertRedirect(response, "error");
        AssertNonceCookieCleared(response);
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // A nonce from another flow (the attacker's own browser) does not match this state.
    [Fact]
    public async Task Callback_WithNonceFromAnotherFlow_IsRejected()
    {
        var (state, _) = await AuthorizeAsync();
        string otherNonce;
        using (var scope = _factory.Services.CreateScope())
        {
            otherNonce = (await scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>()
                .IssueAsync(StoreId, DisabledManagerId)).BrowserNonce;
        }

        var response = await CallbackAsync(state, "c", otherNonce);

        AssertRedirect(response, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Callback_WithProviderError_ClearsCookie_AndBurnsState()
    {
        var (state, nonce) = await AuthorizeAsync();

        var response = await _client.SendAsync(CallbackRequest(
            $"{CallbackPath}?state={Uri.EscapeDataString(state)}&error=access_denied&error_description=line1%0D%0Afake-log-line", nonce));
        AssertRedirect(response, "error");
        AssertNonceCookieCleared(response);

        var retry = await CallbackAsync(state, "code-1", nonce);
        AssertRedirect(retry, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Callback_WithIssuedState_LinksThatStoreOnce_AndReplayIsRejected()
    {
        var (state, nonce) = await AuthorizeAsync();

        var first = await CallbackAsync(state, "code-1", nonce);
        AssertRedirect(first, "success");
        AssertNonceCookieCleared(first);
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(StoreId, "code-1", It.IsAny<CancellationToken>()), Times.Once);

        var replay = await CallbackAsync(state, "attacker-code", nonce);
        AssertRedirect(replay, "error");
        AssertNonceCookieCleared(replay);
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
        var response = await _client.SendAsync(CallbackRequest(url, "some-nonce"));

        AssertRedirect(response, "error");
        AssertNonceCookieCleared(response);
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Callback_WithTamperedState_IsRejected()
    {
        var (state, nonce) = await AuthorizeAsync();
        var tampered = (state[0] == 'A' ? 'B' : 'A') + state[1..];

        var response = await CallbackAsync(tampered, "c", nonce);

        AssertRedirect(response, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Consume_AfterExpiry_ReturnsNull()
    {
        MercadoPagoOAuthStateIssue issued;
        using (var scope = _factory.Services.CreateScope())
        {
            var store = NewStore(scope, TimeSpan.Zero);
            issued = await store.IssueAsync(StoreId, ManagerId);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var store = NewStore(scope, IMercadoPagoOAuthStateStore.Lifetime + TimeSpan.FromSeconds(1));
            Assert.Null(await store.ConsumeAsync(issued.State, issued.BrowserNonce));
        }
    }

    // Reviewer Low / Security P3-2: expired rows are purged without issuing a new state.
    [Fact]
    public async Task PurgeExpired_RemovesOldRows_KeepsLiveOnes()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            await NewStore(scope, TimeSpan.FromDays(-3)).IssueAsync(StoreId, DisabledManagerId);
            await NewStore(scope, TimeSpan.Zero).IssueAsync(StoreId, ManagerId);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>().PurgeExpiredAsync());
        }

        await using var context = _fixture.CreateContext();
        var remaining = await context.MercadoPagoOAuthStates.SingleAsync();
        Assert.Equal(ManagerId, remaining.UserId);
    }

    [Fact]
    public async Task Consume_WhenInitiatorIsNoLongerActiveManager_ReturnsNull()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>();
        var issued = await store.IssueAsync(StoreId, DisabledManagerId);

        Assert.Null(await store.ConsumeAsync(issued.State, issued.BrowserNonce));
    }

    [Fact]
    public async Task Consume_Concurrently_GrantsExactlyOnce()
    {
        MercadoPagoOAuthStateIssue issued;
        using (var scope = _factory.Services.CreateScope())
        {
            issued = await scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>().IssueAsync(StoreId, ManagerId);
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            using var scope = _factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>().ConsumeAsync(issued.State, issued.BrowserNonce);
        }));

        var grant = Assert.Single(results, r => r is not null);
        Assert.Equal(new MercadoPagoOAuthStateGrant(StoreId, ManagerId), grant);
    }

    private async Task<(string State, string Nonce)> AuthorizeAsync()
    {
        using var response = await SendAuthorizeAsync(StoreId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(_capturedState);
        var cookie = Assert.Single(SetCookieHeaders(response), h => h.StartsWith(NonceCookie + "=", StringComparison.Ordinal));
        return (_capturedState!, CookieValue(cookie));
    }

    private async Task<HttpResponseMessage> SendAuthorizeAsync(Guid storeId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/stores/{storeId}/settings/mercadopago/oauth/authorize");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ManagerToken());
        return await _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> CallbackAsync(string state, string code, string? cookie) =>
        _client.SendAsync(CallbackRequest($"{CallbackPath}?state={Uri.EscapeDataString(state)}&code={code}", cookie));

    private static HttpRequestMessage CallbackRequest(string url, string? cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{NonceCookie}={cookie}");
        }
        return request;
    }

    private static IEnumerable<string> SetCookieHeaders(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];

    private static string CookieValue(string setCookie) =>
        setCookie[(NonceCookie.Length + 1)..].Split(';')[0];

    private static void AssertNonceCookieCleared(HttpResponseMessage response)
    {
        var header = Assert.Single(SetCookieHeaders(response), h => h.StartsWith(NonceCookie + "=", StringComparison.Ordinal));
        var lower = header.ToLowerInvariant();
        Assert.Equal(string.Empty, CookieValue(header));
        Assert.Contains("expires=thu, 01 jan 1970", lower);
        Assert.Contains("path=/", lower);
        Assert.Contains("secure", lower);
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

public class MercadoPagoOAuthLogSanitizerTests
{
    [Fact]
    public void SanitizeForLog_ReplacesControlCharacters_AndCapsLength()
    {
        Assert.Null(ArggonStores.Api.Controllers.StoresController.SanitizeForLog(null));
        Assert.Equal("a__b", ArggonStores.Api.Controllers.StoresController.SanitizeForLog("a\r\nb"));
        Assert.Equal("x\u2028y".Replace('\u2028', '_'), ArggonStores.Api.Controllers.StoresController.SanitizeForLog("x\u2028y"));
        Assert.Equal(200, ArggonStores.Api.Controllers.StoresController.SanitizeForLog(new string('z', 5000))!.Length);
    }
}
