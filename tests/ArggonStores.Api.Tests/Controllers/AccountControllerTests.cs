using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Account;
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

                        ["RateLimiting:Login:PermitLimit"] = "100",
                        ["RateLimiting:Register:PermitLimit"] = "100",


                        ["Antiforgery:CookieSecurePolicy"] = "SameAsRequest",


                        ["Authentication:CustomerCookie:Secure"] = secureCookie ? "true" : "false"
                    };

                    if (parentDomain != null)
                        overrides["Authentication:CustomerCookie:ParentDomain"] = parentDomain;

                    config.AddInMemoryCollection(overrides);
                });
            });
    }



    [Fact]
    public async Task Register_Login_Me_FullFlow_Succeeds()
    {
        var email = $"flow_{Guid.NewGuid():N}@test.com";
        var auth = await RegisterAsync(email);

        Assert.NotEmpty(auth.AccessToken);
        Assert.Equal(email, auth.Customer.Email);


        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        me.Headers.Authorization = new("Bearer", auth.AccessToken);
        var meResponse = await _client.SendAsync(me);
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        var meBody = await meResponse.Content.ReadFromJsonAsync<CustomerDto>();
        Assert.Equal(email, meBody!.Email);


        var anonResponse = await _client.GetAsync("/api/account/me");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResponse.StatusCode);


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
    public async Task PasswordResetRoutes_AreRetired_NoPostHandler()
    {





        var requestResponse = await _client.PostAsJsonAsync(
            "/api/account/password-reset/request",
            new { email = $"retired_{Guid.NewGuid():N}@test.com" });
        var confirmResponse = await _client.PostAsJsonAsync(
            "/api/account/password-reset/confirm",
            new { email = $"retired_{Guid.NewGuid():N}@test.com", token = "any-token", newPassword = "NewPassw0rd2!" });

        Assert.Equal(HttpStatusCode.MethodNotAllowed, requestResponse.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, confirmResponse.StatusCode);
    }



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

        using var factory = CreateAccountFactory(secureCookie: false);


        var clientA = factory.CreateClient();
        var email = $"chgsessions_{Guid.NewGuid():N}@test.com";
        var registerResponse = await SendRegisterAsync(email, clientA);
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);
        var familyAToken = ExtractCookieValue(registerResponse, CookieName);
        Assert.NotNull(familyAToken);


        var clientB = factory.CreateClient();
        var loginResponse = await SendLoginAsync(email, clientB);
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        var authB = await loginResponse.Content.ReadFromJsonAsync<CustomerAuthResponse>();
        Assert.NotNull(authB);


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


        var refreshClient = factory.CreateClient();
        using var refreshA = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest { RefreshToken = familyAToken })
        };
        refreshA.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(refreshClient));
        Assert.Equal(HttpStatusCode.Unauthorized, (await refreshClient.SendAsync(refreshA)).StatusCode);


        using var refreshB = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest())
        };
        refreshB.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(clientB));
        Assert.Equal(HttpStatusCode.OK, (await clientB.SendAsync(refreshB)).StatusCode);


        var oldLogin = await SendLoginAsync(email, factory.CreateClient());
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);

        var newLoginRequest = new HttpRequestMessage(HttpMethod.Post, "/api/account/login")
        {
            Content = JsonContent.Create(new CustomerLoginRequest { Email = email, Password = "NewPassw0rd2!" })
        };
        newLoginRequest.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(clientB));
        Assert.Equal(HttpStatusCode.OK, (await clientB.SendAsync(newLoginRequest)).StatusCode);
    }



    [Fact]
    public async Task Login_SetsHardenedSessionCookie()
    {
        var email = $"cookie_{Guid.NewGuid():N}@test.com";
        await RegisterAsync(email);

        var response = await SendLoginAsync(email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var setCookie = ExtractSetCookieHeader(response, CookieName);
        Assert.NotNull(setCookie);

        var lower = setCookie.ToLowerInvariant();
        Assert.Contains("httponly", lower);
        Assert.Contains("secure", lower);
        Assert.Contains("samesite=lax", lower);

        Assert.Contains("path=/api/account", lower);
        Assert.Contains("max-age=", lower);
    }

    [Fact]
    public async Task Login_SetsScriptReadableSessionHint_AlongsideTheHttpOnlySessionCookie()
    {



        var email = $"hint_{Guid.NewGuid():N}@test.com";
        await RegisterAsync(email);

        var response = await SendLoginAsync(email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var hint = ExtractSetCookieHeader(response, AccountCookies.SessionHint);
        Assert.NotNull(hint);
        Assert.StartsWith($"{AccountCookies.SessionHint}=1", hint);
        var lower = hint.ToLowerInvariant();
        Assert.DoesNotContain("httponly", lower);
        Assert.Contains("path=/", lower);
        Assert.Contains("samesite=lax", lower);
        Assert.Contains("secure", lower);
        Assert.Contains("max-age=", lower);


        var session = ExtractSetCookieHeader(response, CookieName);
        Assert.NotNull(session);
        Assert.Contains("httponly", session!.ToLowerInvariant());
    }

    [Fact]
    public async Task Refresh_RotatesToken_AndKeepsTheSessionHint()
    {
        using var factory = CreateAccountFactory(secureCookie: false);
        var client = factory.CreateClient();

        var email = $"hintrefresh_{Guid.NewGuid():N}@test.com";
        var registerResponse = await SendRegisterAsync(email, client);
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);

        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest())
        };
        refresh.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(client));
        var refreshResponse = await client.SendAsync(refresh);

        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);
        Assert.NotNull(ExtractSetCookieHeader(refreshResponse, CookieName));
        Assert.NotNull(ExtractSetCookieHeader(refreshResponse, AccountCookies.SessionHint));
    }

    [Fact]
    public async Task Refresh_WithInvalidToken_ClearsTheSessionHint()
    {
        using var factory = CreateAccountFactory(secureCookie: false);
        var client = factory.CreateClient();

        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest { RefreshToken = "not-a-valid-token" })
        };
        refresh.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(client));
        var response = await client.SendAsync(refresh);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var hint = ExtractSetCookieHeader(response, AccountCookies.SessionHint);
        Assert.NotNull(hint);
        Assert.Contains("expires=", hint, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", hint.ToLowerInvariant());
    }

    [Fact]
    public async Task Refresh_RotatesToken_WithCookieTransport()
    {


        using var factory = CreateAccountFactory(secureCookie: false);
        var client = factory.CreateClient();

        var email = $"rotate_{Guid.NewGuid():N}@test.com";
        var registerResponse = await SendRegisterAsync(email, client);
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);

        var oldToken = ExtractCookieValue(registerResponse, CookieName);
        Assert.NotNull(oldToken);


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




        var reuseClient = factory.CreateClient();
        var reuse = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest { RefreshToken = oldToken })
        };
        reuse.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(reuseClient));
        Assert.Equal(HttpStatusCode.Unauthorized, (await reuseClient.SendAsync(reuse)).StatusCode);
    }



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


        var staffRefreshToken = await LoginStaffAndGetRefreshTokenAsync();
        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/account/refresh")
        {
            Content = JsonContent.Create(new CustomerRefreshRequest { RefreshToken = staffRefreshToken })
        };
        refresh.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(_client));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(refresh)).StatusCode);
    }



    [Fact]
    public async Task Logout_RevokesFamily_DeletesCookie_AndBlocksSubsequentRefresh()
    {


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


        var deletedCookie = ExtractSetCookieHeader(logoutResponse, CookieName);
        Assert.NotNull(deletedCookie);
        Assert.StartsWith($"{CookieName}=", deletedCookie, StringComparison.Ordinal);
        var deletedValue = deletedCookie.Split(';', 2)[0][(CookieName.Length + 1)..];
        Assert.Equal(string.Empty, deletedValue);
        Assert.Contains("expires=", deletedCookie, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("path=/api/account", deletedCookie.ToLowerInvariant());



        var deletedHint = ExtractSetCookieHeader(logoutResponse, AccountCookies.SessionHint);
        Assert.NotNull(deletedHint);
        Assert.StartsWith($"{AccountCookies.SessionHint}=", deletedHint);
        Assert.Contains("expires=", deletedHint, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", deletedHint.ToLowerInvariant());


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
    public async Task Login_WithParentDomainConfigured_SetsCookieDomainAttribute()
    {


        using var factory = CreateAccountFactory(secureCookie: false, parentDomain: "testdomain");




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



    private async Task<string> GetAntiforgeryTokenAsync(HttpClient client, string? bearerToken = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/account/antiforgery/token");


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
        request.Headers.Add(AntiforgeryHeader, "pending");
        return SendWithFreshAntiforgeryTokenAsync(client, request);
    }

    private async Task<HttpResponseMessage> SendWithFreshAntiforgeryTokenAsync(HttpClient client, HttpRequestMessage request)
    {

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
