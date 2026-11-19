using System.Linq.Expressions;
using System.Net;
using System.Net.Http;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.MercadoPago;
using ErrorOr;
using MercadoPago.Client.OAuth;
using MercadoPago.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Unit tests for <see cref="MercadoPagoOAuthService"/> (design D2 amendment —
/// OAuth <c>test_token</c>). When <c>MercadoPagoApplication:UseTestToken</c> is true
/// (local/dev) the authorization-code exchange goes through the official REST endpoint
/// <c>POST https://api.mercadopago.com/oauth/token</c> with <c>test_token=true</c> to
/// obtain sandbox credentials; when false (production) the SDK path is used unchanged.
/// </summary>
public class MercadoPagoOAuthServiceUnitTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-1111-2222-3333-444444444444");

    private const string ClientId = "APP_ID_123";
    private const string ClientSecret = "APP_SECRET_456";
    private const string RedirectUri = "http://localhost:5000/api/stores/settings/mercadopago/oauth/callback";

    private const string SandboxTokenResponse = """
        {
          "access_token": "TEST-ACCESS-TOKEN",
          "token_type": "Bearer",
          "expires_in": 15552000,
          "scope": "offline_access read write",
          "user_id": 3351884554,
          "refresh_token": "TG-SANDBOX-REFRESH",
          "public_key": "TEST-9c...public_key",
          "live_mode": false
        }
        """;

    private const string LiveTokenResponse = """
        {
          "access_token": "APP_USR-ACCESS-TOKEN",
          "token_type": "Bearer",
          "expires_in": 15552000,
          "scope": "offline_access read write",
          "user_id": 3351884554,
          "refresh_token": "TG-APP-REFRESH",
          "public_key": "APP_USR-public_key",
          "live_mode": true
        }
        """;

    private const string ErrorResponse = """
        { "message": "invalid refresh token", "error": "invalid_grant", "status": 400 }
        """;

    private const string UsersMeResponse = """
        {
          "id": 3351884554,
          "email": "seller-test@testuser.com",
          "nickname": "TESTUSER123"
        }
        """;

    [Fact]
    public async Task HandleAuthorizationCallback_UseTestTokenTrue_CallsRestEndpointWithTestToken()
    {
        var settings = NewSettings(useTestToken: true);
        var restHandler = new FakeHttpMessageHandler(RouteResponses);
        var service = CreateService(settings, new HttpClient(restHandler), new OAuthClient());

        var result = await service.HandleAuthorizationCallbackAsync(StoreId, "auth-code-123");

        Assert.True(result.IsSuccess);
        Assert.Equal(2, restHandler.Requests.Count);
        var oauthRequest = restHandler.Requests[0];
        Assert.Equal("https://api.mercadopago.com/oauth/token", oauthRequest.Uri);
        Assert.Equal("application/json", oauthRequest.ContentType);
        Assert.Contains("\"client_id\":\"APP_ID_123\"", oauthRequest.Body, StringComparison.Ordinal);
        Assert.Contains("\"client_secret\":\"APP_SECRET_456\"", oauthRequest.Body, StringComparison.Ordinal);
        Assert.Contains("\"grant_type\":\"authorization_code\"", oauthRequest.Body, StringComparison.Ordinal);
        Assert.Contains("\"code\":\"auth-code-123\"", oauthRequest.Body, StringComparison.Ordinal);
        Assert.Contains($"\"redirect_uri\":\"{RedirectUri}\"", oauthRequest.Body, StringComparison.Ordinal);
        Assert.Contains("\"test_token\":\"true\"", oauthRequest.Body, StringComparison.Ordinal);

        var meRequest = restHandler.Requests[1];
        Assert.Equal("https://api.mercadopago.com/users/me", meRequest.Uri);
        Assert.Equal("Bearer TEST-ACCESS-TOKEN", meRequest.Authorization);
    }

    [Fact]
    public async Task HandleAuthorizationCallback_UseTestTokenTrue_PersistsSandboxCredentials()
    {
        var settings = NewSettings(useTestToken: true);
        var restHandler = new FakeHttpMessageHandler(RouteResponses);
        var (service, added) = CreateServiceWithCapture(settings, new HttpClient(restHandler), new OAuthClient());

        var result = await service.HandleAuthorizationCallbackAsync(StoreId, "auth-code-123");

        Assert.True(result.IsSuccess);
        Assert.NotNull(added.Value);
        Assert.True(added.Value.MercadoPagoEnabled);
        Assert.Equal("ENC:TEST-ACCESS-TOKEN", added.Value.MercadoPagoAccessTokenEncrypted);
        Assert.Equal("ENC:TG-SANDBOX-REFRESH", added.Value.MercadoPagoRefreshTokenEncrypted);
        Assert.Equal("TEST-9c...public_key", added.Value.MercadoPagoPublicKey);
        Assert.Equal("sandbox", added.Value.MercadoPagoMode);
        Assert.Equal("3351884554", added.Value.MercadoPagoUserId);
        Assert.Equal("3351884554", added.Value.MercadoPagoCollectorId);
        Assert.Equal("seller-test@testuser.com", added.Value.MercadoPagoSellerEmail);
    }

    [Fact]
    public async Task HandleAuthorizationCallback_UseTestTokenTrue_NonSuccessReturnsFailure()
    {
        var settings = NewSettings(useTestToken: true);
        var restHandler = new FakeHttpMessageHandler(_ => JsonResponse(HttpStatusCode.BadRequest, ErrorResponse));
        var service = CreateService(settings, new HttpClient(restHandler), new OAuthClient());

        var result = await service.HandleAuthorizationCallbackAsync(StoreId, "auth-code-123");

        Assert.True(result.IsError);
        Assert.Contains("falló", result.FirstError.Description, StringComparison.OrdinalIgnoreCase);
        Assert.Single(restHandler.Requests);
    }

    [Fact]
    public async Task HandleAuthorizationCallback_UseTestTokenFalse_UsesSdkAndNotRest()
    {
        var settings = NewSettings(useTestToken: false);
        var restHandler = new FakeHttpMessageHandler(r =>
            r.Uri.Contains("/users/me", StringComparison.Ordinal)
                ? JsonResponse(HttpStatusCode.OK, UsersMeResponse)
                : throw new InvalidOperationException("REST OAuth token must not be called."));
        var sdkHttp = new CapturingHttpClient(LiveTokenResponse);
        var service = CreateService(settings, new HttpClient(restHandler), new OAuthClient(sdkHttp));

        var result = await service.HandleAuthorizationCallbackAsync(StoreId, "auth-code-123");

        Assert.True(result.IsSuccess);
        Assert.Equal(1, sdkHttp.RequestCount);
        Assert.DoesNotContain(restHandler.Requests, r => r.Uri.Contains("/oauth/token", StringComparison.Ordinal));
    }

    [Fact]
    public async Task HandleAuthorizationCallback_UseTestTokenFalse_UsesSdkAndPersistsProdMode()
    {
        var settings = NewSettings(useTestToken: false);
        var sdkHttp = new CapturingHttpClient(LiveTokenResponse);
        var (service, added) = CreateServiceWithCapture(settings, new HttpClient(new FakeHttpMessageHandler(_ => throw new InvalidOperationException())), new OAuthClient(sdkHttp));

        var result = await service.HandleAuthorizationCallbackAsync(StoreId, "auth-code-123");

        Assert.True(result.IsSuccess);
        Assert.NotNull(added.Value);
        Assert.Equal("prod", added.Value.MercadoPagoMode);
        Assert.Equal("ENC:APP_USR-ACCESS-TOKEN", added.Value.MercadoPagoAccessTokenEncrypted);
    }

    [Fact]
    public async Task HandleAuthorizationCallback_SellerEmailLookupFails_StillLinksWithoutEmail()
    {
        var settings = NewSettings(useTestToken: true);
        var restHandler = new FakeHttpMessageHandler(r =>
            r.Uri.Contains("/users/me", StringComparison.Ordinal)
                ? throw new InvalidOperationException("users/me failed")
                : JsonResponse(HttpStatusCode.OK, SandboxTokenResponse));
        var (service, added) = CreateServiceWithCapture(settings, new HttpClient(restHandler), new OAuthClient());

        var result = await service.HandleAuthorizationCallbackAsync(StoreId, "auth-code-123");

        Assert.True(result.IsSuccess);
        Assert.NotNull(added.Value);
        Assert.Null(added.Value.MercadoPagoSellerEmail);
        Assert.True(added.Value.MercadoPagoEnabled);
    }

    [Fact]
    public async Task HandleAuthorizationCallback_MpUserAlreadyLinkedToOtherStore_ReturnsConflict_AndDoesNotPersist()
    {
        var otherStoreId = Guid.Parse("bbbbbbbb-1111-2222-3333-444444444444");
        var other = new StoreSettings(Guid.NewGuid(), otherStoreId);
        other.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: "ENC:OTHER",
            publicKey: "TEST-other",
            webhookSecretEncrypted: null,
            mode: "sandbox",
            collectorId: "3351884554",
            userId: "3351884554",
            refreshTokenEncrypted: null,
            authorizedAt: DateTime.UtcNow,
            sellerEmail: "other@testuser.com");

        var settings = NewSettings(useTestToken: true);
        var restHandler = new FakeHttpMessageHandler(RouteResponses);
        var (service, added) = CreateServiceWithCapture(settings, new HttpClient(restHandler), new OAuthClient(), [other]);

        var result = await service.HandleAuthorizationCallbackAsync(StoreId, "auth-code-123");

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Conflict, result.FirstError.Type);
        Assert.Contains("otra tienda", result.FirstError.Description, StringComparison.OrdinalIgnoreCase);
        Assert.Null(added.Value);
        // Code exchange happened (needed user_id); no SaveChanges-driven add.
        Assert.Contains(restHandler.Requests, r => r.Uri.Contains("/oauth/token", StringComparison.Ordinal));
    }

    [Fact]
    public async Task HandleAuthorizationCallback_MpUserAlreadyLinkedToSameStore_AllowsRelink()
    {
        var existing = new StoreSettings(Guid.NewGuid(), StoreId);
        existing.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: "ENC:OLD",
            publicKey: "TEST-old",
            webhookSecretEncrypted: null,
            mode: "sandbox",
            collectorId: "3351884554",
            userId: "3351884554",
            refreshTokenEncrypted: null,
            authorizedAt: DateTime.UtcNow.AddDays(-1),
            sellerEmail: "old@testuser.com");

        var settings = NewSettings(useTestToken: true);
        var restHandler = new FakeHttpMessageHandler(RouteResponses);
        var (service, added) = CreateServiceWithCapture(settings, new HttpClient(restHandler), new OAuthClient(), [existing]);

        var result = await service.HandleAuthorizationCallbackAsync(StoreId, "auth-code-123");

        Assert.True(result.IsSuccess);
        // Re-link updates the tracked entity in place (no Add).
        Assert.Null(added.Value);
        Assert.Equal("ENC:TEST-ACCESS-TOKEN", existing.MercadoPagoAccessTokenEncrypted);
        Assert.Equal("seller-test@testuser.com", existing.MercadoPagoSellerEmail);
    }

    [Fact]
    public async Task HandleAuthorizationCallback_HappyPath_LinksNewMpUser()
    {
        var settings = NewSettings(useTestToken: true);
        var restHandler = new FakeHttpMessageHandler(RouteResponses);
        var (service, added) = CreateServiceWithCapture(settings, new HttpClient(restHandler), new OAuthClient());

        var result = await service.HandleAuthorizationCallbackAsync(StoreId, "auth-code-123");

        Assert.True(result.IsSuccess);
        Assert.NotNull(added.Value);
        Assert.Equal("3351884554", added.Value!.MercadoPagoUserId);
        Assert.Equal("seller-test@testuser.com", added.Value.MercadoPagoSellerEmail);
    }

    // ── Fixture helpers ───────────────────────────────────────────────────────

    private static MercadoPagoApplicationSettings NewSettings(bool useTestToken) => new()
    {
        ClientId = ClientId,
        ClientSecret = ClientSecret,
        RedirectUri = RedirectUri,
        AccessToken = "PLATFORM_ACCESS_TOKEN",
        UseTestToken = useTestToken
    };

    private static MercadoPagoOAuthService CreateService(
        MercadoPagoApplicationSettings settings,
        HttpClient httpClient,
        OAuthClient oauthClient,
        IEnumerable<StoreSettings>? seed = null)
        => CreateServiceWithCapture(settings, httpClient, oauthClient, seed).Service;

    private static (MercadoPagoOAuthService Service, Box<StoreSettings> Added) CreateServiceWithCapture(
        MercadoPagoApplicationSettings settings,
        HttpClient httpClient,
        OAuthClient oauthClient,
        IEnumerable<StoreSettings>? seed = null)
    {
        var protector = new Mock<IStoreCredentialProtector>();
        protector
            .Setup(p => p.EncryptAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string value, CancellationToken _) => $"ENC:{value}");

        var options = new DbContextOptionsBuilder<PosDbContext>().Options;
        var dbContext = new Mock<PosDbContext>(options);
        var dbSet = DbSetMock.Create<StoreSettings>(seed ?? Array.Empty<StoreSettings>());
        var added = new Box<StoreSettings>();
        dbSet.Setup(d => d.Add(It.IsAny<StoreSettings>())).Callback<StoreSettings>(s => added.Value = s);
        dbContext.Setup(c => c.Set<StoreSettings>()).Returns(dbSet.Object);
        dbContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        var service = new MercadoPagoOAuthService(
            Options.Create(settings),
            protector.Object,
            dbContext.Object,
            oauthClient,
            tenant,
            new NpgsqlDbExceptionInspector(),
            NullLogger<MercadoPagoOAuthService>.Instance,
            httpClient);

        return (service, added);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string content)
        => new(status)
        {
            Content = new StringContent(content, System.Text.Encoding.UTF8, "application/json")
        };

    private static HttpResponseMessage RouteResponses(CapturedRequest request)
        => request.Uri.Contains("/users/me", StringComparison.Ordinal)
            ? JsonResponse(HttpStatusCode.OK, UsersMeResponse)
            : JsonResponse(HttpStatusCode.OK, SandboxTokenResponse);

    // ── In-memory DbSet mock (EF Core async query provider over a List<T>) ────

    private static class DbSetMock
    {
        public static Mock<DbSet<T>> Create<T>(IEnumerable<T> data) where T : class
        {
            var queryable = data.AsQueryable();
            var dbSet = new Mock<DbSet<T>>();
            dbSet.As<IQueryable<T>>().Setup(m => m.Provider).Returns(new TestAsyncQueryProvider<T>(queryable.Provider));
            dbSet.As<IQueryable<T>>().Setup(m => m.Expression).Returns(queryable.Expression);
            dbSet.As<IQueryable<T>>().Setup(m => m.ElementType).Returns(queryable.ElementType);
            dbSet.As<IQueryable<T>>().Setup(m => m.GetEnumerator()).Returns(() => queryable.GetEnumerator());
            return dbSet;
        }
    }

    private sealed class TestAsyncQueryProvider<TEntity> : IAsyncQueryProvider
    {
        private readonly IQueryProvider _inner;

        public TestAsyncQueryProvider(IQueryProvider inner) => _inner = inner;

        public IQueryable CreateQuery(Expression expression) => new TestAsyncEnumerable<TEntity>(expression);

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => new TestAsyncEnumerable<TElement>(expression);

        public object? Execute(Expression expression) => _inner.Execute(expression);

        public TResult Execute<TResult>(Expression expression) => _inner.Execute<TResult>(expression);

        public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
        {
            if (typeof(TResult).IsGenericType && typeof(TResult).GetGenericTypeDefinition() == typeof(Task<>))
            {
                var resultType = typeof(TResult).GetGenericArguments()[0];
                var innerResult = _inner.Execute(expression);

                var fromResult = typeof(Task).GetMethod(nameof(Task.FromResult), System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)!
                    .MakeGenericMethod(resultType);

                return (TResult)fromResult.Invoke(null, new[] { innerResult })!;
            }

            return _inner.Execute<TResult>(expression);
        }
    }

    private sealed class TestAsyncEnumerable<T> : EnumerableQuery<T>, IAsyncEnumerable<T>, IQueryable<T>
    {
        public TestAsyncEnumerable(IEnumerable<T> enumerable)
            : base(enumerable)
        {
        }

        public TestAsyncEnumerable(Expression expression)
            : base(expression)
        {
        }

        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
            => new TestAsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());

        IQueryProvider IQueryable.Provider => new TestAsyncQueryProvider<T>(this);
    }

    private sealed class TestAsyncEnumerator<T> : IAsyncEnumerator<T>
    {
        private readonly IEnumerator<T> _inner;

        public TestAsyncEnumerator(IEnumerator<T> inner) => _inner = inner;

        public T Current => _inner.Current;

        public ValueTask<bool> MoveNextAsync() => new(_inner.MoveNext());

        public ValueTask DisposeAsync()
        {
            _inner.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    // ── Fake REST HttpClient handler ──────────────────────────────────────────

    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<CapturedRequest, HttpResponseMessage> _responder;

        public FakeHttpMessageHandler(Func<CapturedRequest, HttpResponseMessage> responder) => _responder = responder;

        public List<CapturedRequest> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? string.Empty
                : request.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
            var captured = new CapturedRequest(
                request.RequestUri!.ToString(),
                body,
                request.Content?.Headers.ContentType?.MediaType,
                request.Headers.Authorization?.ToString());
            Requests.Add(captured);
            return Task.FromResult(_responder(captured));
        }
    }

    private sealed record CapturedRequest(string Uri, string Body, string? ContentType, string? Authorization);

    private sealed class Box<T>
    {
        public T? Value { get; set; }
    }

    // ── Fake MercadoPago SDK IHttpClient (drives the SDK OAuth path) ──────────

    private sealed class CapturingHttpClient(string responseContent) : MercadoPago.Http.IHttpClient
    {
        private readonly List<MercadoPagoRequest> _requests = new();

        public int RequestCount => _requests.Count;

        public Task<MercadoPagoResponse> SendAsync(
            MercadoPagoRequest request,
            IRetryStrategy retryStrategy,
            CancellationToken cancellationToken)
        {
            _requests.Add(request);
            return Task.FromResult(new MercadoPagoResponse(200, new Dictionary<string, string>(), responseContent));
        }
    }
}
