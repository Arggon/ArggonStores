using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Auth;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration tests for the customer account endpoints (/api/account/*): session
/// cookie hardening, antiforgery on mutations, customer/staff subject separation and
/// refresh rotation (openspec change add-customer-accounts, group 3).
/// </summary>
public class AccountControllerTests : IClassFixture<PostgreSqlDatabaseFixture<AccountControllerTests>>, IAsyncLifetime
{
    private const string CookieName = "arggonstores.customer.refresh";
    private const string AntiforgeryHeader = "X-CSRF-TOKEN";
    private const string StrongPassword = "Passw0rd1!";
    private const string StaffUsername = "account-tests-staff";
    private const string StaffPassword = "StaffPass123!";

    private readonly PostgreSqlDatabaseFixture<AccountControllerTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    public AccountControllerTests(PostgreSqlDatabaseFixture<AccountControllerTests> fixture)
    {
        _fixture = fixture;
        _factory = CreateAccountFactory(secureCookie: true);
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        if (!await context.Users.AnyAsync(u => u.Username == StaffUsername))
        {
            context.Users.Add(new User
            {
                Id = Guid.NewGuid(),
                Username = StaffUsername,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(StaffPassword),
                FullName = "Staff Subject",
                Role = UserRole.Cashier,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private WebApplicationFactory<Program> CreateAccountFactory(
        bool secureCookie,
        string? parentDomain = null)
    {
        return new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var overrides = new Dictionary<string, string?>
                    {
                        // avoid rate-limit interference across this class's tests
                        ["RateLimiting:Login:PermitLimit"] = "100",
                        ["RateLimiting:Register:PermitLimit"] = "100",
                        // Antiforgery cookies are Always-secure in every real environment;
                        // tests over plain HTTP override the policy (test-side only).
                        ["Antiforgery:CookieSecurePolicy"] = "SameAsRequest",
                        // Secure cookies are not replayed over plain HTTP by the cookie
                        // container; tests that exercise cookie transport use secure=false.
                        ["Authentication:CustomerCookie:Secure"] = secureCookie ? "true" : "false"
                    };

                    if (parentDomain != null)
                        overrides["Authentication:CustomerCookie:ParentDomain"] = parentDomain;

                    config.AddInMemoryCollection(overrides);
                });
            });
    }

    // ── 3.1 endpoints ──

    [Fact]
    public async Task Register_Login_Me_FullFlow_Succeeds()
    {
        var email = $"flow_{Guid.NewGuid():N}@test.com";
        var auth = await RegisterAsync(email);

        Assert.NotEmpty(auth.AccessToken);
        Assert.Equal(email, auth.Customer.Email);

        // /me with the customer access token
        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        me.Headers.Authorization = new("Bearer", auth.AccessToken);
        var meResponse = await _client.SendAsync(me);
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        var meBody = await meResponse.Content.ReadFromJsonAsync<CustomerDto>();
        Assert.Equal(email, meBody!.Email);

        // /me without a token is rejected
        var anonResponse = await _client.GetAsync("/api/account/me");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResponse.StatusCode);

        // login also works
        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/account/login")
        {
            Content = JsonContent.Create(new CustomerLoginRequest { Email = email, Password = StrongPassword })
        };
        login.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(_client));
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(login)).StatusCode);
    }

    [Fact]
    public async Task Register_WithDuplicateEmail_Returns409()
    {
        var email = $"dup_{Guid.NewGuid():N}@test.com";
        await RegisterAsync(email);

        var token = await GetAntiforgeryTokenAsync(_client);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/register")
        {
            Content = JsonContent.Create(new CustomerRegisterRequest
            {
                Email = email,
                Password = StrongPassword,
                FullName = "Second Customer"
            })
        };
        request.Headers.Add(AntiforgeryHeader, token);
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task UpdateProfile_RequiresCustomerAuth_AndAppliesChanges()
    {
        var auth = await RegisterAsync($"profile_{Guid.NewGuid():N}@test.com");

        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/account/profile")
        {
            Content = JsonContent.Create(new CustomerProfileUpdateRequest { FullName = "Updated Name", Phone = null })
        };
        request.Headers.Authorization = new("Bearer", auth.AccessToken);
        request.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(_client, auth.AccessToken));

        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<CustomerDto>();
        Assert.Equal("Updated Name", updated!.FullName);

        // a staff token must NOT satisfy the Customer policy
        var staffToken = await LoginStaffAsync();
        using var staffRequest = new HttpRequestMessage(HttpMethod.Put, "/api/account/profile")
        {
            Content = JsonContent.Create(new CustomerProfileUpdateRequest { FullName = "Hijacked" })
        };
        staffRequest.Headers.Authorization = new("Bearer", staffToken);
        staffRequest.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(_client, staffToken));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(staffRequest)).StatusCode);
    }

    [Fact]
    public async Task PasswordResetRequest_ResponseIsIdentical_ForKnownAndUnknownEmail()
    {
        var email = $"reset_{Guid.NewGuid():N}@test.com";
        await RegisterAsync(email);
        var token = await GetAntiforgeryTokenAsync(_client);

        var known = await PostResetRequest(email, token);
        var unknown = await PostResetRequest($"nobody_{Guid.NewGuid():N}@test.com", token);

        Assert.Equal(HttpStatusCode.OK, known.StatusCode);
        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal(await known.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());

        // the (hashed) reset material must NEVER appear in the HTTP response
        Assert.DoesNotContain(
            await GetStoredResetTokenHashAsync(email),
            await known.Content.ReadAsStringAsync(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PasswordResetConfirm_SetsNewPassword_AndRevokesRefreshFamily()
    {
        var email = $"resetconfirm_{Guid.NewGuid():N}@test.com";
        var registerResponse = await SendRegisterAsync(email);
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);
        var oldRefreshToken = ExtractCookieValue(registerResponse, CookieName);
        Assert.NotNull(oldRefreshToken);

        // Seed a single-use reset token directly (delivery layer is deferred); only the
        // hash lands in the database, mirroring the service behaviour.
        var rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
        await using (var context = _fixture.CreateContext())
        {
            var customer = await context.Customers.SingleAsync(c => c.Email == email);
            customer.SetPasswordResetToken(tokenHash, DateTime.UtcNow.AddMinutes(10), DateTime.UtcNow);
            await context.SaveChangesAsync();
        }

        var confirmResponse = await PostResetConfirmAsync(email, rawToken, "NewPassw0rd2!");
        Assert.Equal(HttpStatusCode.OK, confirmResponse.StatusCode);

        // the token is single-use
        Assert.Equal(HttpStatusCode.BadRequest, (await PostResetConfirmAsync(email, rawToken, "AnotherPass3!")).StatusCode);

        // the pre-reset refresh token (sent via cookie or body) is revoked → 401
        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest { RefreshToken = oldRefreshToken })
        };
        refresh.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(_client));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(refresh)).StatusCode);
    }

    // ── change-password (openspec add-customer-checkout-profile, task 3.1) ──

    [Fact]
    public async Task ChangePassword_WithWrongCurrentPassword_IsRejected()
    {
        var auth = await RegisterAsync($"chgwrong_{Guid.NewGuid():N}@test.com");

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/change-password")
        {
            Content = JsonContent.Create(new CustomerChangePasswordRequest
            {
                CurrentPassword = "WrongPassw0rd1",
                NewPassword = "NewPassw0rd2!"
            })
        };
        request.Headers.Authorization = new("Bearer", auth.AccessToken);
        request.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(_client, auth.AccessToken));

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_Succeeds_RotatesPassword_AndRevokesOtherSessions()
    {
        // Secure=false so cookie containers replay the session cookie (as a browser would).
        using var factory = CreateAccountFactory(secureCookie: false);

        // Device A registers → refresh family A.
        var clientA = factory.CreateClient();
        var email = $"chgsessions_{Guid.NewGuid():N}@test.com";
        var registerResponse = await SendRegisterAsync(email, clientA);
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);
        var familyAToken = ExtractCookieValue(registerResponse, CookieName);
        Assert.NotNull(familyAToken);

        // Device B logs in with the credentials → refresh family B (cookie + bearer).
        var clientB = factory.CreateClient();
        var loginResponse = await SendLoginAsync(email, clientB);
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        var authB = await loginResponse.Content.ReadFromJsonAsync<CustomerAuthResponse>();
        Assert.NotNull(authB);

        // Device B changes the password: its own session must survive.
        using var change = new HttpRequestMessage(HttpMethod.Post, "/api/account/change-password")
        {
            Content = JsonContent.Create(new CustomerChangePasswordRequest
            {
                CurrentPassword = StrongPassword,
                NewPassword = "NewPassw0rd2!"
            })
        };
        change.Headers.Authorization = new("Bearer", authB.AccessToken);
        change.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(clientB, authB.AccessToken));
        var changeResponse = await clientB.SendAsync(change);
        Assert.Equal(HttpStatusCode.OK, changeResponse.StatusCode);

        // Device A's refresh family is revoked → 401.
        var refreshClient = factory.CreateClient();
        using var refreshA = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest { RefreshToken = familyAToken })
        };
        refreshA.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(refreshClient));
        Assert.Equal(HttpStatusCode.Unauthorized, (await refreshClient.SendAsync(refreshA)).StatusCode);

        // Device B's session survives the change.
        using var refreshB = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest())
        };
        refreshB.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(clientB));
        Assert.Equal(HttpStatusCode.OK, (await clientB.SendAsync(refreshB)).StatusCode);

        // The old password no longer works; the new one does.
        var oldLogin = await SendLoginAsync(email, factory.CreateClient());
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);

        var newLoginRequest = new HttpRequestMessage(HttpMethod.Post, "/api/account/login")
        {
            Content = JsonContent.Create(new CustomerLoginRequest { Email = email, Password = "NewPassw0rd2!" })
        };
        newLoginRequest.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(clientB));
        Assert.Equal(HttpStatusCode.OK, (await clientB.SendAsync(newLoginRequest)).StatusCode);
    }

    // ── 3.2 cookie attributes ──

    [Fact]
    public async Task Login_SetsHardenedSessionCookie()
    {
        var email = $"cookie_{Guid.NewGuid():N}@test.com";
        await RegisterAsync(email); // ensure the account exists

        var response = await SendLoginAsync(email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var setCookie = ExtractSetCookieHeader(response, CookieName);
        Assert.NotNull(setCookie);

        var lower = setCookie.ToLowerInvariant();
        Assert.Contains("httponly", lower);
        Assert.Contains("secure", lower);
        Assert.Contains("samesite=lax", lower);
        // scoped to the customer account endpoints only (cookie hardening L1)
        Assert.Contains("path=/api/account", lower);
        Assert.Contains("max-age=", lower); // derived from Jwt:RefreshTokenExpiryDays
    }

    [Fact]
    public async Task Refresh_RotatesToken_WithCookieTransport()
    {
        // Cookie transport requires the cookie to be replayed; Secure cookies are not sent
        // over plain HTTP by the cookie container, so this factory disables Secure.
        using var factory = CreateAccountFactory(secureCookie: false);
        var client = factory.CreateClient();

        var email = $"rotate_{Guid.NewGuid():N}@test.com";
        var registerResponse = await SendRegisterAsync(email, client);
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);

        var oldToken = ExtractCookieValue(registerResponse, CookieName);
        Assert.NotNull(oldToken);

        // Refresh using ONLY the cookie (empty body token) — the container replays it
        var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest())
        };
        refresh.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(client));
        var refreshResponse = await client.SendAsync(refresh);
        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);

        var body = await refreshResponse.Content.ReadFromJsonAsync<CustomerRefreshResponse>();
        Assert.NotNull(body);
        Assert.NotEmpty(body.AccessToken);
        Assert.Equal(email, body.Customer.Email);

        var newToken = ExtractCookieValue(refreshResponse, CookieName);
        Assert.NotNull(newToken);
        Assert.NotEqual(oldToken, newToken);

        // reuse of the rotated token is detected → whole family revoked. A fresh client
        // is used so the (rotated) cookie in the first client's container cannot mask the
        // presented body token.
        var reuseClient = factory.CreateClient();
        var reuse = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest { RefreshToken = oldToken })
        };
        reuse.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(reuseClient));
        Assert.Equal(HttpStatusCode.Unauthorized, (await reuseClient.SendAsync(reuse)).StatusCode);
    }

    // ── 3.3 antiforgery ──

    [Fact]
    public async Task Mutation_WithoutAntiforgeryToken_IsRejected()
    {
        var response = await _client.PostAsJsonAsync("/api/account/login", new CustomerLoginRequest
        {
            Email = "someone@test.com",
            Password = StrongPassword
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ── 3.4 subject separation ──

    [Fact]
    public async Task CustomerToken_IsRejectedOnStaffEndpoint()
    {
        var auth = await RegisterAsync($"staffisland_{Guid.NewGuid():N}@test.com");

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/products");
        request.Headers.Authorization = new("Bearer", auth.AccessToken);
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task StaffToken_IsRejectedOnCustomerEndpoints()
    {
        var staffToken = await LoginStaffAsync();

        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        me.Headers.Authorization = new("Bearer", staffToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(me)).StatusCode);

        // a staff refresh token must not renew a customer session
        var staffRefreshToken = await LoginStaffAndGetRefreshTokenAsync();
        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest { RefreshToken = staffRefreshToken })
        };
        refresh.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(_client));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(refresh)).StatusCode);
    }

    // ── 4.1 validation: logout ──

    [Fact]
    public async Task Logout_RevokesFamily_DeletesCookie_AndBlocksSubsequentRefresh()
    {
        // Secure=false so the test client's cookie container actually replays the
        // session cookie (as a browser would), letting logout revoke the family.
        using var factory = CreateAccountFactory(secureCookie: false);
        var client = factory.CreateClient();

        var email = $"logout_{Guid.NewGuid():N}@test.com";
        var registerResponse = await SendRegisterAsync(email, client);
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);
        var refreshToken = ExtractCookieValue(registerResponse, CookieName);
        Assert.NotNull(refreshToken);
        var auth = await registerResponse.Content.ReadFromJsonAsync<CustomerAuthResponse>();

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/account/logout");
        logout.Headers.Authorization = new("Bearer", auth!.AccessToken);
        logout.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(client, auth.AccessToken));
        var logoutResponse = await client.SendAsync(logout);

        Assert.Equal(HttpStatusCode.OK, logoutResponse.StatusCode);

        // the session cookie is deleted (empty value + expiry in the Set-Cookie header)
        var deletedCookie = ExtractSetCookieHeader(logoutResponse, CookieName);
        Assert.NotNull(deletedCookie);
        Assert.StartsWith($"{CookieName}=", deletedCookie, StringComparison.Ordinal);
        var deletedValue = deletedCookie.Split(';', 2)[0][(CookieName.Length + 1)..];
        Assert.Equal(string.Empty, deletedValue);
        Assert.Contains("expires=", deletedCookie, StringComparison.OrdinalIgnoreCase);
        // deletion must target the same Path the cookie was set with (cookie hardening L1)
        Assert.Contains("path=/api/account", deletedCookie.ToLowerInvariant());

        // the refresh family was revoked → presenting the old token afterwards is 401
        var refreshClient = factory.CreateClient();
        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest { RefreshToken = refreshToken })
        };
        refresh.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(refreshClient));
        Assert.Equal(HttpStatusCode.Unauthorized, (await refreshClient.SendAsync(refresh)).StatusCode);
    }

    [Fact]
    public async Task Logout_WithoutAntiforgeryToken_IsRejected()
    {
        var auth = await RegisterAsync($"logoutaf_{Guid.NewGuid():N}@test.com");

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/account/logout");
        logout.Headers.Authorization = new("Bearer", auth.AccessToken);

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendAsync(logout)).StatusCode);
    }

    // ── 4.1 validation: antiforgery negatives for every mutation ──

    [Fact]
    public async Task Register_WithoutAntiforgeryToken_IsRejected()
    {
        var response = await _client.PostAsJsonAsync("/api/account/register", new CustomerRegisterRequest
        {
            Email = $"noaf_{Guid.NewGuid():N}@test.com",
            Password = StrongPassword,
            FullName = "No Anti Forgery"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithoutAntiforgeryToken_IsRejected()
    {
        var response = await _client.PostAsJsonAsync("/api/account/refresh", new CustomerRefreshRequest());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ProfileUpdate_WithoutAntiforgeryToken_IsRejected()
    {
        var auth = await RegisterAsync($"profileaf_{Guid.NewGuid():N}@test.com");

        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/account/profile")
        {
            Content = JsonContent.Create(new CustomerProfileUpdateRequest { FullName = "Sneaky Update" })
        };
        request.Headers.Authorization = new("Bearer", auth.AccessToken);

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task PasswordResetRequest_WithoutAntiforgeryToken_IsRejected()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/account/password-reset/request",
            new CustomerPasswordResetRequestRequest { Email = $"noaf_{Guid.NewGuid():N}@test.com" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PasswordResetConfirm_WithoutAntiforgeryToken_IsRejected()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/account/password-reset/confirm",
            new CustomerPasswordResetConfirmRequest
            {
                Email = $"noaf_{Guid.NewGuid():N}@test.com",
                Token = "any-token",
                NewPassword = "NewPassw0rd3!"
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ── 4.1 validation: cross-subdomain cookie Domain attribute ──

    [Fact]
    public async Task Login_WithParentDomainConfigured_SetsCookieDomainAttribute()
    {
        // Proves the cross-subdomain path: an explicit ParentDomain must be emitted as a
        // leading-dot Domain attribute so every storefront subdomain shares the session.
        using var factory = CreateAccountFactory(secureCookie: false, parentDomain: "testdomain");
        // the cookie container cannot hold a cookie whose Domain is foreign to
        // localhost; the Domain attribute itself is what this test asserts, so
        // disable client-side cookie handling and forward the antiforgery cookie
        // manually on each mutation.
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var email = $"domain_{Guid.NewGuid():N}@test.com";

        var registerResponse = await SendWithManualAntiforgeryCookieAsync(client, () =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/register")
            {
                Content = JsonContent.Create(new CustomerRegisterRequest
                {
                    Email = email,
                    Password = StrongPassword,
                    FullName = "Test Customer"
                })
            };
            return Task.FromResult(request);
        });
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);

        var loginResponse = await SendWithManualAntiforgeryCookieAsync(client, () =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/login")
            {
                Content = JsonContent.Create(new CustomerLoginRequest { Email = email, Password = StrongPassword })
            };
            return Task.FromResult(request);
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var setCookie = ExtractSetCookieHeader(loginResponse, CookieName);
        Assert.NotNull(setCookie);
        Assert.Contains("domain=.testdomain", setCookie.ToLowerInvariant());
    }

    /// <summary>
    /// Sends a mutation with the antiforgery cookie+header pair forwarded manually
    /// (no cookie container), for clients that cannot hold cookies with a foreign
    /// Domain attribute (cross-subdomain cookie tests).
    /// </summary>
    private async Task<HttpResponseMessage> SendWithManualAntiforgeryCookieAsync(
        HttpClient client, Func<Task<HttpRequestMessage>> requestFactory)
    {
        using var tokenRequest = new HttpRequestMessage(HttpMethod.Get, "/api/account/antiforgery/token");
        var tokenResponse = await client.SendAsync(tokenRequest);
        tokenResponse.EnsureSuccessStatusCode();
        var body = await tokenResponse.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>();

        var antiforgeryCookie = tokenResponse.Headers
            .TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(c => c.Contains("antiforgery", StringComparison.OrdinalIgnoreCase))
            : null;
        Assert.NotNull(antiforgeryCookie);
        var cookiePair = antiforgeryCookie.Split(';', 2)[0];

        var request = await requestFactory();
        request.Headers.Add(AntiforgeryHeader, body!.Token);
        request.Headers.Add("Cookie", cookiePair);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Refresh_WithExpiredAccessToken_AndAnonymousAntiforgeryToken_Succeeds()
    {
        // Documented WASM sharp edge: the access token is short-lived and the refresh
        // endpoint is anonymous — an expired (or absent) access token must NOT block the
        // refresh as long as the antiforgery token was fetched anonymously. Lifetime
        // validation is re-enabled here so the expired token is genuinely rejected by
        // the authentication middleware, mirroring production behaviour.
        using var factory = CreateAccountFactory(secureCookie: false)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.PostConfigure<JwtBearerOptions>(
                        JwtBearerDefaults.AuthenticationScheme,
                        options => options.TokenValidationParameters.ValidateLifetime = true);
                });
            });
        var client = factory.CreateClient();

        var email = $"expired_{Guid.NewGuid():N}@test.com";
        var registerResponse = await SendRegisterAsync(email, client);
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);
        var refreshToken = ExtractCookieValue(registerResponse, CookieName);
        Assert.NotNull(refreshToken);

        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest { RefreshToken = refreshToken })
        };
        // the bearer token is expired; the antiforgery token is fetched without auth
        refresh.Headers.Authorization = new("Bearer", GenerateExpiredCustomerToken());
        refresh.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(client));

        var refreshResponse = await client.SendAsync(refresh);

        if (!refreshResponse.IsSuccessStatusCode)
            throw new InvalidOperationException(await refreshResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);
        var body = await refreshResponse.Content.ReadFromJsonAsync<CustomerRefreshResponse>();
        Assert.NotNull(body);
        Assert.NotEmpty(body.AccessToken);
        Assert.Equal(email, body.Customer.Email);
    }

    // ── helpers ──

    private async Task<string> GetAntiforgeryTokenAsync(HttpClient client, string? bearerToken = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/account/antiforgery/token");
        // Authenticated mutations must fetch the token with the same identity: the
        // framework binds the token to the user's NameIdentifier claim.
        if (bearerToken != null)
            request.Headers.Authorization = new("Bearer", bearerToken);

        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>();
        Assert.NotNull(body);
        Assert.NotEmpty(body.Token);
        Assert.Equal(AntiforgeryHeader, body.HeaderName);
        return body.Token;
    }

    private async Task<CustomerAuthResponse> RegisterAsync(string email)
    {
        var response = await SendRegisterAsync(email);
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<CustomerAuthResponse>();
        Assert.NotNull(auth);
        return auth;
    }

    private Task<HttpResponseMessage> SendRegisterAsync(string email, HttpClient? client = null)
    {
        client ??= _client;
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/register")
        {
            Content = JsonContent.Create(new CustomerRegisterRequest
            {
                Email = email,
                Password = StrongPassword,
                FullName = "Test Customer",
                Phone = "+5491100000000"
            })
        };
        request.Headers.Add(AntiforgeryHeader, "pending"); // replaced below
        return SendWithFreshAntiforgeryTokenAsync(client, request);
    }

    private async Task<HttpResponseMessage> SendWithFreshAntiforgeryTokenAsync(HttpClient client, HttpRequestMessage request)
    {
        // fetch a fresh token/cookie pair right before sending so the pair always matches
        request.Headers.Remove(AntiforgeryHeader);
        request.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(client));
        return await client.SendAsync(request);
    }

    private Task<HttpResponseMessage> SendLoginAsync(string email, HttpClient? client = null)
    {
        client ??= _client;
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/login")
        {
            Content = JsonContent.Create(new CustomerLoginRequest { Email = email, Password = StrongPassword })
        };
        return SendWithFreshAntiforgeryTokenAsync(client, request);
    }

    private async Task<HttpResponseMessage> PostResetRequest(string email, string antiforgeryToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/password-reset/request")
        {
            Content = JsonContent.Create(new CustomerPasswordResetRequestRequest { Email = email })
        };
        request.Headers.Add(AntiforgeryHeader, antiforgeryToken);
        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostResetConfirmAsync(string email, string token, string newPassword)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/password-reset/confirm")
        {
            Content = JsonContent.Create(new CustomerPasswordResetConfirmRequest
            {
                Email = email,
                Token = token,
                NewPassword = newPassword
            })
        };
        request.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(_client));
        return await _client.SendAsync(request);
    }

    private async Task<string> GetStoredResetTokenHashAsync(string email)
    {
        await using var context = _fixture.CreateContext();
        var customer = await context.Customers.AsNoTracking().SingleAsync(c => c.Email == email);
        return customer.PasswordResetTokenHash ?? string.Empty;
    }

    private async Task<string> LoginStaffAsync()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = StaffUsername,
            Password = StaffPassword
        });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(body);
        return body.AccessToken;
    }

    private async Task<string> LoginStaffAndGetRefreshTokenAsync()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = StaffUsername,
            Password = StaffPassword
        });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(body);
        return body.RefreshToken;
    }

    /// <summary>
    /// Builds a syntactically valid but long-expired customer JWT (same secret/issuer/
    /// audience as the test factory) to simulate the WASM sharp edge where refresh is
    /// called after the in-memory access token has already lapsed.
    /// </summary>
    private static string GenerateExpiredCustomerToken()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(
            "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired"));
        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: new List<Claim>
            {
                new("UserId", Guid.NewGuid().ToString()),
                new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            },
            notBefore: DateTime.UtcNow.AddHours(-2),
            expires: DateTime.UtcNow.AddHours(-1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string? ExtractSetCookieHeader(HttpResponseMessage response, string cookieName)
    {
        return response.Headers
            .FirstOrDefault(h => h.Key.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase))
            .Value.FirstOrDefault(v => v.StartsWith($"{cookieName}=", StringComparison.Ordinal));
    }

    private static string? ExtractCookieValue(HttpResponseMessage response, string cookieName)
    {
        var header = ExtractSetCookieHeader(response, cookieName);
        if (header == null)
            return null;
        var pair = header.Split(';', 2)[0];
        return pair[(cookieName.Length + 1)..];
    }
}
