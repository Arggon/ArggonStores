using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArggonStores.Application.Auth;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Auth;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// #928: once a store is deactivated its staff can't sign in, can't refresh, and
/// access tokens issued before the deactivation stop working (401).
/// </summary>
public class InactiveStoreAuthTests : IClassFixture<PostgreSqlDatabaseFixture<InactiveStoreAuthTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("92800000-0000-0000-0000-000000000001");
    private const string Username = "manager928";
    private const string Password = "Manager928Pass!";

    private readonly PostgreSqlDatabaseFixture<InactiveStoreAuthTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    public InactiveStoreAuthTests(PostgreSqlDatabaseFixture<InactiveStoreAuthTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder().WithStore(StoreId, "Store 928", "Addr", "store-928").SaveAsync(_fixture.ConnectionString);

        await using var context = _fixture.CreateContext();
        context.Users.Add(new User
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            Username = Username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password),
            FullName = "Manager 928",
            Role = UserRole.Manager,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static string WithoutTraceId(string body) =>
        System.Text.RegularExpressions.Regex.Replace(body, "\"traceId\":\"[^\"]*\"", "\"traceId\":\"\"");

    private Task<HttpResponseMessage> LoginAsync() =>
        _client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Username = Username, Password = Password });

    private async Task<HttpResponseMessage> GetStaffEndpointAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/stores/{StoreId}/version");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await _client.SendAsync(request);
    }

    private async Task DeactivateStoreAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var stores = scope.ServiceProvider.GetRequiredService<IStoreService>();
        Assert.True(await stores.DeleteAsync(StoreId));
    }

    [Fact]
    public async Task ActiveStore_LoginRefreshAndStaffEndpoint_Succeed()
    {
        var login = await LoginAsync();
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var tokens = (await login.Content.ReadFromJsonAsync<LoginResponse>())!;

        Assert.Equal(HttpStatusCode.OK, (await GetStaffEndpointAsync(tokens.AccessToken)).StatusCode);

        var refresh = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest { RefreshToken = tokens.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
    }

    [Fact]
    public async Task DeactivatedStore_Login_Returns401LikeBadCredentials()
    {
        await DeactivateStoreAsync();

        var login = await LoginAsync();
        var badPassword = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Username = Username, Password = "wrong" });

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        Assert.Equal(badPassword.StatusCode, login.StatusCode);
        Assert.Equal(WithoutTraceId(await badPassword.Content.ReadAsStringAsync()), WithoutTraceId(await login.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task DeactivatedStore_Refresh_Returns401()
    {
        var tokens = (await (await LoginAsync()).Content.ReadFromJsonAsync<LoginResponse>())!;

        await DeactivateStoreAsync();

        var refresh = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest { RefreshToken = tokens.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task DeactivatedStore_ExistingAccessToken_Returns401OnStaffEndpoint()
    {
        var tokens = (await (await LoginAsync()).Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.Equal(HttpStatusCode.OK, (await GetStaffEndpointAsync(tokens.AccessToken)).StatusCode);

        await DeactivateStoreAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetStaffEndpointAsync(tokens.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task DeactivatedStore_RevokesStaffRefreshTokens()
    {
        var tokens = (await (await LoginAsync()).Content.ReadFromJsonAsync<LoginResponse>())!;

        await DeactivateStoreAsync();

        await using var context = _fixture.CreateContext();
        var userId = context.Users.Single(u => u.Username == Username).Id;
        Assert.All(context.RefreshTokens.Where(rt => rt.UserId == userId).ToList(), rt => Assert.NotNull(rt.RevokedAt));
        Assert.NotEmpty(tokens.RefreshToken);
    }
}
