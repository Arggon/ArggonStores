using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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
/// Security #724: authorize issues a one-time 60 s ticket; the anonymous start endpoint redeems
/// it once (top-level navigation), sets the per-store <c>__Host-</c> nonce cookie first-party and
/// redirects to MercadoPago; the anonymous callback only accepts a state it issued, once, in the
/// browser holding that cookie. The raw store id that dev used as <c>state</c> must be rejected.
/// </summary>
public class MercadoPagoOAuthStateTests : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoOAuthStateTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("7a240000-0000-0000-0000-000000000001");
    private static readonly Guid OtherStoreId = Guid.Parse("7a240000-0000-0000-0000-000000000002");
    private static readonly Guid ManagerId = Guid.Parse("7a240000-0000-0000-0000-0000000000a1");
    private static readonly Guid DisabledManagerId = Guid.Parse("7a240000-0000-0000-0000-0000000000a2");
    private static readonly Guid OtherManagerId = Guid.Parse("7a240000-0000-0000-0000-0000000000a3");

    private const string CallbackPath = "/api/stores/settings/mercadopago/oauth/callback";
    private const string CookiePrefix = "__Host-mp_oauth_nonce_";
    /// <summary>Manager SPA origin used as Referer on legitimate <c>/oauth/start</c> navigations (#752).</summary>
    private const string PosOrigin = "https://pos.arggon.test";
    /// <summary>Second allowed origin (public-origin transition: the old SWA host stays allowed).</summary>
    private const string LegacyPosOrigin = "https://legacy-pos.arggon.test";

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

        // #752: start requires Origin/Referer in Cors:AllowedOrigins. Tests send Referer: PosOrigin.
        var extra = new Dictionary<string, string?>
        {
            ["Cors:AllowAnyOrigin"] = "false",
            ["Cors:AllowedOrigins:0"] = PosOrigin,
            // Public-origin transition (docs/runbooks/public-origin.md): AppHost emits the extra
            // origins as Cors__AllowedOrigins__1..N.
            ["Cors:AllowedOrigins:1"] = LegacyPosOrigin
        };
        _factory = new IntegrationTestFactory(fixture.ConnectionString, extra).WithWebHostBuilder(builder =>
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
            .WithUser(OtherManagerId, "oauth-manager-b", "Test123!", "OAuth Manager B", UserRole.Manager, OtherStoreId)
            .WithUser(DisabledManagerId, "oauth-manager-off", "Test123!", "OAuth Manager Off", UserRole.Manager, StoreId, isActive: false)
            .SaveAsync(_fixture.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    // ── Step 1: authorize issues a one-time ticket ─────────────────────────

    [Fact]
    public async Task Authorize_IssuesOpaqueTicketBoundToManagerAndStore_AndSetsNoCookie()
    {
        using var response = await SendAuthorizeAsync(StoreId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Cross-site in prod: authorize must not rely on Set-Cookie.
        Assert.DoesNotContain(SetCookieHeaders(response), h => h.StartsWith(CookiePrefix, StringComparison.Ordinal));

        var ticket = TicketFrom(await response.Content.ReadFromJsonAsync<MercadoPagoOAuthAuthorizationUrlDto>());
        Assert.False(Guid.TryParse(ticket, out _));
        Assert.Equal(43, ticket.Length);

        await using var context = _fixture.CreateContext();
        var row = await context.MercadoPagoOAuthStates.SingleAsync();
        Assert.Equal(StoreId, row.StoreId);
        Assert.Equal(ManagerId, row.UserId);
        Assert.Equal(64, row.TicketHash.Length);
        Assert.NotEqual(ticket, row.TicketHash);
        Assert.Null(row.StateHash);
        Assert.Null(row.BrowserNonceHash);
        Assert.Null(row.StartedAt);
        Assert.InRange(row.ExpiresAt - row.CreatedAt, TimeSpan.FromSeconds(59), TimeSpan.FromSeconds(60));
        _oauthService.Verify(s => s.GetAuthorizationUrlAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Reviewer Medium: a Manager targeting another store gets 403 and no row is created.
    [Fact]
    public async Task Authorize_ForAnotherStore_Returns403_AndCreatesNoTicket()
    {
        using var response = await SendAuthorizeAsync(OtherStoreId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.False(await context.MercadoPagoOAuthStates.AnyAsync());
    }

    // Security P3: rate limit per Manager and store, enforced in the database.
    [Fact]
    public async Task Authorize_OverThePerManagerStoreLimit_Returns429()
    {
        for (var i = 0; i < IMercadoPagoOAuthStateStore.MaxIssuesPerWindow; i++)
        {
            using var ok = await SendAuthorizeAsync(StoreId);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        using var limited = await SendAuthorizeAsync(StoreId);
        Assert.Equal((HttpStatusCode)429, limited.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task Authorize_Again_RevokesTheEarlierTicket()
    {
        var first = await AuthorizeAsync();
        await AuthorizeAsync();

        using var response = await SendStartAsync(StoreId, first);
        AssertRedirect(response, "error");
        AssertNonceCookieCleared(response, StoreId);
    }

    // ── Step 2: start redeems the ticket, sets the cookie, redirects to MP ───

    [Fact]
    public async Task Start_WithValidTicket_SetsFirstPartyHostCookie_AndRedirectsToMercadoPago()
    {
        var ticket = await AuthorizeAsync();

        using var response = await SendStartAsync(StoreId, ticket);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://auth.mercadopago.com/authorization?state=", response.Headers.Location!.OriginalString);
        Assert.NotNull(_capturedState);
        _oauthService.Verify(s => s.GetAuthorizationUrlAsync(StoreId, _capturedState!, It.IsAny<CancellationToken>()), Times.Once);

        var setCookie = Assert.Single(SetCookieHeaders(response), h => h.StartsWith(CookieName(StoreId) + "=", StringComparison.Ordinal));
        var lower = setCookie.ToLowerInvariant();
        Assert.Contains("path=/", lower);
        Assert.Contains("secure", lower);
        Assert.Contains("httponly", lower);
        Assert.Contains("samesite=lax", lower);
        Assert.DoesNotContain("domain=", lower);
        Assert.Equal(43, CookieValue(setCookie, StoreId).Length);

        await using var context = _fixture.CreateContext();
        var row = await context.MercadoPagoOAuthStates.SingleAsync();
        Assert.NotNull(row.StartedAt);
        Assert.NotEqual(_capturedState, row.StateHash);
        Assert.NotEqual(row.StateHash, row.BrowserNonceHash);
        Assert.InRange(row.ExpiresAt - row.StartedAt!.Value, TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task Start_WithReusedTicket_IsRejected()
    {
        var ticket = await AuthorizeAsync();
        using (var first = await SendStartAsync(StoreId, ticket))
        {
            Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        }

        using var reuse = await SendStartAsync(StoreId, ticket);
        AssertRedirect(reuse, "error");
        AssertNonceCookieCleared(reuse, StoreId);
        _oauthService.Verify(s => s.GetAuthorizationUrlAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Start_WithTicketForAnotherStore_IsRejected_AndDoesNotBurnIt()
    {
        var ticket = await AuthorizeAsync();

        using var wrongStore = await SendStartAsync(OtherStoreId, ticket);
        AssertRedirect(wrongStore, "error");
        Assert.DoesNotContain(SetCookieHeaders(wrongStore), h => h.StartsWith(CookieName(OtherStoreId) + "=", StringComparison.Ordinal) && CookieValue(h, OtherStoreId).Length > 0);
        _oauthService.Verify(s => s.GetAuthorizationUrlAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        using var rightStore = await SendStartAsync(StoreId, ticket);
        Assert.Equal(HttpStatusCode.Redirect, rightStore.StatusCode);
        Assert.StartsWith("https://auth.mercadopago.com/", rightStore.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Start_WithExpiredTicket_ReturnsNull()
    {
        string ticket;
        using (var scope = _factory.Services.CreateScope())
        {
            ticket = (await NewStore(scope, TimeSpan.Zero).IssueTicketAsync(StoreId, ManagerId))!;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var store = NewStore(scope, IMercadoPagoOAuthStateStore.TicketLifetime + TimeSpan.FromSeconds(1));
            Assert.Null(await store.StartAsync(StoreId, ticket));
        }
    }

    // Wrong Manager: the ticket's initiator is no longer an active Manager of the store.
    [Fact]
    public async Task Start_WhenInitiatorIsNoLongerActiveManager_ReturnsNull_AndBurnsTicket()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>();
        var ticket = (await store.IssueTicketAsync(StoreId, DisabledManagerId))!;

        Assert.Null(await store.StartAsync(StoreId, ticket));

        await using var context = _fixture.CreateContext();
        Assert.NotNull((await context.MercadoPagoOAuthStates.SingleAsync()).ConsumedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-ticket")]
    public async Task Start_WithMissingOrForgedTicket_IsRejected(string? ticket)
    {
        // Allowed Referer so the #752 origin gate does not mask the ticket check.
        using var response = await SendStartAsync(StoreId, ticket, referer: PosOrigin);

        AssertRedirect(response, "error");
        AssertNonceCookieCleared(response, StoreId);
    }

    [Fact]
    public async Task Start_Concurrently_RedeemsExactlyOnce()
    {
        string ticket;
        using (var scope = _factory.Services.CreateScope())
        {
            ticket = (await scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>().IssueTicketAsync(StoreId, ManagerId))!;
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            using var scope = _factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>().StartAsync(StoreId, ticket);
        }));

        var issued = Assert.Single(results, r => r is not null);
        Assert.Equal(StoreId, issued!.StoreId);
        Assert.Equal(ManagerId, issued.UserId);
    }

    // ── End to end with a real cookie jar (Reviewer: no hand-injected Cookie header) ──

    [Fact]
    public async Task FullFlow_WithBrowserCookieJar_LinksStore_UsingTheCookieTheServerSet()
    {
        using var browser = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });

        var ticket = await AuthorizeAsync(browser, StoreId);
        using var start = await SendStartAsync(StoreId, ticket, client: browser);
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var state = StateFromLocation(start);

        // The callback request carries only what the cookie jar stored from the start response.
        using var callback = await browser.GetAsync($"{CallbackPath}?state={Uri.EscapeDataString(state)}&code=code-jar");
        AssertRedirect(callback, "success");
        AssertNonceCookieCleared(callback, StoreId);
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(StoreId, "code-jar", It.IsAny<CancellationToken>()), Times.Once);

        // Another browser (empty jar) cannot complete a flow with a leaked state link.
        var ticket2 = await AuthorizeAsync(browser, StoreId);
        using var start2 = await SendStartAsync(StoreId, ticket2, client: browser);
        var state2 = StateFromLocation(start2);
        using var victim = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
        using var victimCallback = await victim.GetAsync($"{CallbackPath}?state={Uri.EscapeDataString(state2)}&code=victim-code");
        AssertRedirect(victimCallback, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), "victim-code", It.IsAny<CancellationToken>()), Times.Never);
    }

    // Reviewer Low: a flow for a second store in the same browser must not overwrite the
    // first store's nonce cookie (cookies are named per store).
    [Fact]
    public async Task TwoStoresInOneBrowser_BothFlowsComplete()
    {
        using var browser = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });

        var ticketA = await AuthorizeAsync(browser, StoreId);
        using var startA = await SendStartAsync(StoreId, ticketA, client: browser);
        var stateA = StateFromLocation(startA);

        var ticketB = await AuthorizeAsync(browser, OtherStoreId, OtherManagerId);
        using var startB = await SendStartAsync(OtherStoreId, ticketB, client: browser);
        var stateB = StateFromLocation(startB);

        using var callbackA = await browser.GetAsync($"{CallbackPath}?state={Uri.EscapeDataString(stateA)}&code=code-a");
        AssertRedirect(callbackA, "success");
        using var callbackB = await browser.GetAsync($"{CallbackPath}?state={Uri.EscapeDataString(stateB)}&code=code-b");
        AssertRedirect(callbackB, "success");

        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(StoreId, "code-a", It.IsAny<CancellationToken>()), Times.Once);
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(OtherStoreId, "code-b", It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── Step 3: callback (existing cases) ───────────────────────────────────

    // Reviewer High / Security #724 login CSRF: the state link replayed in a browser that
    // does not hold the initiator's nonce cookie must not exchange the code.
    [Fact]
    public async Task Callback_WithoutNonceCookie_IsRejectedWithoutCodeExchange_AndStateIsBurned()
    {
        var (state, nonce) = await StartFlowAsync();

        var response = await CallbackAsync(state, "victim-code", cookie: null);
        AssertRedirect(response, "error");
        AssertNonceCookieCleared(response, StoreId);

        // QA: a valid state with no cookie fails closed and is burned in the database.
        await using (var context = _fixture.CreateContext())
        {
            Assert.NotNull((await context.MercadoPagoOAuthStates.SingleAsync()).ConsumedAt);
        }

        // The state is burned: the right cookie afterwards does not resurrect it.
        var retry = await CallbackAsync(state, "code-1", nonce);
        AssertRedirect(retry, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Callback_WithWrongNonceCookie_IsRejectedWithoutCodeExchange()
    {
        var (state, nonce) = await StartFlowAsync();
        var wrong = (nonce[0] == 'A' ? 'B' : 'A') + nonce[1..];

        var response = await CallbackAsync(state, "victim-code", wrong);

        AssertRedirect(response, "error");
        AssertNonceCookieCleared(response, StoreId);
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // A nonce from another flow (the attacker's own browser) does not match this state.
    [Fact]
    public async Task Callback_WithNonceFromAnotherFlow_IsRejected()
    {
        var (state, _) = await StartFlowAsync();
        string otherNonce;
        using (var scope = _factory.Services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>();
            var ticket = (await store.IssueTicketAsync(OtherStoreId, OtherManagerId))!;
            otherNonce = (await store.StartAsync(OtherStoreId, ticket))!.BrowserNonce;
        }

        var response = await CallbackAsync(state, "c", otherNonce);

        AssertRedirect(response, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Callback_WithProviderError_ClearsCookie_AndBurnsState()
    {
        var (state, nonce) = await StartFlowAsync();

        var response = await _client.SendAsync(CallbackRequest(
            $"{CallbackPath}?state={Uri.EscapeDataString(state)}&error=access_denied&error_description=line1%0D%0Afake-log-line", nonce));
        AssertRedirect(response, "error");
        AssertNonceCookieCleared(response, StoreId);

        var retry = await CallbackAsync(state, "code-1", nonce);
        AssertRedirect(retry, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Callback_WithIssuedState_LinksThatStoreOnce_AndReplayIsRejected()
    {
        var (state, nonce) = await StartFlowAsync();

        var first = await CallbackAsync(state, "code-1", nonce);
        AssertRedirect(first, "success");
        AssertNonceCookieCleared(first, StoreId);
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(StoreId, "code-1", It.IsAny<CancellationToken>()), Times.Once);

        var replay = await CallbackAsync(state, "attacker-code", nonce);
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
        var response = await _client.SendAsync(CallbackRequest(url, "some-nonce"));

        AssertRedirect(response, "error");
        _oauthService.Verify(s => s.HandleAuthorizationCallbackAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Callback_WithTamperedState_IsRejected()
    {
        var (state, nonce) = await StartFlowAsync();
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
            issued = (await store.StartAsync(StoreId, (await store.IssueTicketAsync(StoreId, ManagerId))!))!;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var store = NewStore(scope, IMercadoPagoOAuthStateStore.Lifetime + TimeSpan.FromSeconds(1));
            Assert.Null(await store.ConsumeAsync(issued.State, _ => issued.BrowserNonce));
        }
    }

    // Reviewer Low / Security P3-2: expired rows are purged without issuing a new ticket.
    [Fact]
    public async Task PurgeExpired_RemovesOldRows_KeepsLiveOnes()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            // Live row first: issuing also purges, so issuing the live row after the old one
            // would purge the old row before the explicit purge below (build 197 failure).
            await NewStore(scope, TimeSpan.Zero).IssueTicketAsync(StoreId, ManagerId);
            await NewStore(scope, TimeSpan.FromDays(-3)).IssueTicketAsync(StoreId, DisabledManagerId);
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
    public async Task Consume_Concurrently_GrantsExactlyOnce()
    {
        MercadoPagoOAuthStateIssue issued;
        using (var scope = _factory.Services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>();
            issued = (await store.StartAsync(StoreId, (await store.IssueTicketAsync(StoreId, ManagerId))!))!;
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            using var scope = _factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>().ConsumeAsync(issued.State, _ => issued.BrowserNonce);
        }));

        var grant = Assert.Single(results, r => r is not null);
        Assert.Equal(new MercadoPagoOAuthStateGrant(StoreId, ManagerId), grant);
    }


    // ── Security #752: Origin/Referer gate on /oauth/start ───────────────────

    [Fact]
    public async Task Start_WithAllowedReferer_RedirectsToMercadoPago()
    {
        var ticket = await AuthorizeAsync();
        using var response = await SendStartAsync(StoreId, ticket, referer: PosOrigin);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://auth.mercadopago.com/", response.Headers.Location!.OriginalString);
        Assert.True(response.Headers.TryGetValues("Referrer-Policy", out var policies));
        Assert.Contains("no-referrer", policies);
    }

    [Fact]
    public async Task Start_WithSecondAllowedOriginReferer_RedirectsToMercadoPago()
    {
        var ticket = await AuthorizeAsync();
        using var response = await SendStartAsync(StoreId, ticket, referer: LegacyPosOrigin + "/inventory/store-settings");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://auth.mercadopago.com/", response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData(PosOrigin)]
    [InlineData(LegacyPosOrigin)]
    public async Task CorsPreflight_FromEachAllowedOrigin_EchoesThatOrigin(string origin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, $"/api/stores/{StoreId}/settings/mercadopago/oauth/authorize");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowed));
        Assert.Equal(origin, Assert.Single(allowed));
    }

    [Fact]
    public async Task CorsPreflight_FromUnlistedOrigin_GetsNoAllowOrigin()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, $"/api/stores/{StoreId}/settings/mercadopago/oauth/authorize");
        request.Headers.Add("Origin", "https://evil.example");
        request.Headers.Add("Access-Control-Request-Method", "GET");
        using var response = await _client.SendAsync(request);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Start_MissingOriginAndReferer_RedirectsToError_AndDoesNotCallMp()
    {
        var ticket = await AuthorizeAsync();
        using var response = await SendStartAsync(StoreId, ticket, referer: null, origin: null);
        AssertRedirect(response, "error");
        _oauthService.Verify(
            s => s.GetAuthorizationUrlAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Start_CrossSiteReferer_RedirectsToError()
    {
        var ticket = await AuthorizeAsync();
        using var response = await SendStartAsync(StoreId, ticket, referer: "https://evil.example");
        AssertRedirect(response, "error");
        _oauthService.Verify(
            s => s.GetAuthorizationUrlAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Start_MismatchedOriginDespiteGoodReferer_RedirectsToError()
    {
        var ticket = await AuthorizeAsync();
        using var response = await SendStartAsync(StoreId, ticket, referer: PosOrigin, origin: "https://evil.example");
        AssertRedirect(response, "error");
        _oauthService.Verify(
            s => s.GetAuthorizationUrlAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private Task<string> AuthorizeAsync() => AuthorizeAsync(_client, StoreId);

    private static async Task<string> AuthorizeAsync(HttpClient client, Guid storeId, Guid? managerId = null)
    {
        using var response = await SendAuthorizeAsync(client, storeId, managerId ?? ManagerId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return TicketFrom(await response.Content.ReadFromJsonAsync<MercadoPagoOAuthAuthorizationUrlDto>());
    }

    /// <summary>Authorize plus the real start redirect; returns the state and the cookie the server set.</summary>
    private async Task<(string State, string Nonce)> StartFlowAsync()
    {
        var ticket = await AuthorizeAsync();
        using var response = await SendStartAsync(StoreId, ticket);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Referrer-Policy", out var policies));
        Assert.Contains("no-referrer", policies);
        var cookie = Assert.Single(SetCookieHeaders(response), h => h.StartsWith(CookieName(StoreId) + "=", StringComparison.Ordinal));
        return (StateFromLocation(response), CookieValue(cookie, StoreId));
    }

    private Task<HttpResponseMessage> SendStartAsync(
        Guid storeId,
        string? ticket,
        string? referer = PosOrigin,
        string? origin = null,
        HttpClient? client = null)
    {
        var path = string.IsNullOrEmpty(ticket)
            ? $"/api/stores/{storeId}/settings/mercadopago/oauth/start"
            : StartPath(storeId, ticket);
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (referer is not null)
        {
            request.Headers.Referrer = new Uri(referer.TrimEnd('/') + "/inventory/store-settings");
        }

        if (origin is not null)
        {
            request.Headers.TryAddWithoutValidation("Origin", origin);
        }

        return (client ?? _client).SendAsync(request);
    }

    private Task<HttpResponseMessage> SendAuthorizeAsync(Guid storeId) => SendAuthorizeAsync(_client, storeId, ManagerId);

    private static async Task<HttpResponseMessage> SendAuthorizeAsync(HttpClient client, Guid storeId, Guid managerId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/stores/{storeId}/settings/mercadopago/oauth/authorize");
        var managerStore = managerId == OtherManagerId ? OtherStoreId : StoreId;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ManagerToken(managerId, managerStore));
        return await client.SendAsync(request);
    }

    private static string StartPath(Guid storeId, string ticket) =>
        $"/api/stores/{storeId}/settings/mercadopago/oauth/start?ticket={Uri.EscapeDataString(ticket)}";

    private static string TicketFrom(MercadoPagoOAuthAuthorizationUrlDto? dto)
    {
        Assert.NotNull(dto);
        Assert.Contains("/settings/mercadopago/oauth/start?ticket=", dto!.AuthorizationUrl);
        return Uri.UnescapeDataString(dto.AuthorizationUrl.Split("ticket=")[1]);
    }

    private static string StateFromLocation(HttpResponseMessage response)
    {
        var location = response.Headers.Location!.OriginalString;
        Assert.StartsWith("https://auth.mercadopago.com/authorization?state=", location);
        return Uri.UnescapeDataString(location.Split("state=")[1]);
    }

    private static string CookieName(Guid storeId) => CookiePrefix + storeId.ToString("N");

    private Task<HttpResponseMessage> CallbackAsync(string state, string code, string? cookie) =>
        _client.SendAsync(CallbackRequest($"{CallbackPath}?state={Uri.EscapeDataString(state)}&code={code}", cookie));

    private static HttpRequestMessage CallbackRequest(string url, string? cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{CookieName(StoreId)}={cookie}");
        }
        return request;
    }

    private static IEnumerable<string> SetCookieHeaders(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];

    private static string CookieValue(string setCookie, Guid storeId) =>
        setCookie[(CookieName(storeId).Length + 1)..].Split(';')[0];

    private static void AssertNonceCookieCleared(HttpResponseMessage response, Guid storeId)
    {
        var header = Assert.Single(SetCookieHeaders(response), h => h.StartsWith(CookieName(storeId) + "=", StringComparison.Ordinal));
        var lower = header.ToLowerInvariant();
        Assert.Equal(string.Empty, CookieValue(header, storeId));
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

    private static string ManagerToken(Guid managerId, Guid storeId)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired"));
        var claims = new List<Claim>
        {
            new("UserId", managerId.ToString()),
            new("Username", "oauth-manager"),
            new(ClaimTypes.Role, "Manager"),
            new("StoreId", storeId.ToString()),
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
