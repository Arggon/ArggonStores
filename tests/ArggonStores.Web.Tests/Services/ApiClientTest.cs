using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArggonStores.Shared;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Services;

public class ApiClientTest
{
    private readonly MockHttpMessageHandler _handler;
    private readonly HttpClient _httpClient;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly TestAuthState _authState;
    private readonly IServiceProvider _serviceProvider;
    private readonly TestNavigationManager _navigation;
    private readonly ApiClient _apiClient;
    private readonly UserDto _testUser;

    public ApiClientTest()
    {
        _handler = new MockHttpMessageHandler();
        _httpClient = new HttpClient(_handler) { BaseAddress = new Uri("http://localhost/") };
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Skip
        };
        _authState = new TestAuthState();
        _serviceProvider = new ServiceCollection()
            .AddSingleton<IAuthState>(_authState)
            .BuildServiceProvider();
        _navigation = new TestNavigationManager();
        var tokenManager = new TokenManager(_httpClient, _serviceProvider, _jsonOptions, new FakeCrossTabLock());
        _apiClient = new ApiClient(_httpClient, _jsonOptions, _authState, _navigation, tokenManager);
        _testUser = new UserDto { Id = Guid.NewGuid(), Username = "test", FullName = "Test User", Role = "Admin" };
    }

    [Theory]
    [InlineData(400)]
    [InlineData(404)]
    [InlineData(422)]
    [InlineData(429)]
    [InlineData(500)]
    public async Task GetAsync_NonSuccessStatus_ThrowsApiExceptionWithCorrectStatusCode(int statusCode)
    {
        _handler.AddResponse(new HttpResponseMessage((HttpStatusCode)statusCode)
        {
            Content = new StringContent("{\"error\":\"test error\"}")
        });

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.Equal(statusCode, ex.StatusCode);
    }

    [Fact]
    public async Task GetAsync_204NoContent_ReturnsNull_DoesNotThrow()
    {
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.NoContent));

        var result = await _apiClient.GetAsync<ArggonStores.Shared.CashShift.CashShiftResponse>("/api/cash/current-shift");

        Assert.Null(result);
    }

    [Fact]
    public async Task GetAsync_401_NoAccessToken_ThrowsApiException()
    {
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"unauthorized\"}")
        });

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.Equal(401, ex.StatusCode);
        Assert.Equal(0, _authState.LogoutCount);
    }

    [Fact]
    public async Task GetAsync_NonSuccessStatus_PreservesResponseBody()
    {
        var body = "{\"error\":\"something went wrong\",\"code\":42}";
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(body)
        });

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.NotNull(ex.ResponseBody);
        Assert.Contains("something went wrong", ex.ResponseBody);
    }

    [Fact]
    public async Task PublicGetAsync_401_DoesNotTriggerRefresh_ThrowsApiException()
    {
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"unauthorized\"}")
        });

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.PublicGetAsync<object>("/public"));

        Assert.Equal(401, ex.StatusCode);
        Assert.Equal(0, _authState.LogoutCount);
        Assert.Null(_navigation.NavigatedTo);
    }

    [Fact]
    public async Task AuthenticatedGetAsync_401_TriggersRefresh()
    {
        var refreshJson = MakeRefreshJson("new-access", "new-refresh");

        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(refreshJson, System.Text.Encoding.UTF8, "application/json")
        });
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"data\":\"success\"}", System.Text.Encoding.UTF8, "application/json")
        });

        _authState.AccessToken = "expired-token";
        _authState.RefreshToken = "valid-refresh-token";

        var result = await _apiClient.GetAsync<JsonObject>("/test");

        Assert.NotNull(result);
        Assert.Equal("success", result["data"]?.ToString());
        Assert.Equal(3, _handler.Requests.Count);
        Assert.Equal("/test", _handler.Requests[0].RequestUri?.PathAndQuery);
        Assert.Equal("/api/auth/refresh", _handler.Requests[1].RequestUri?.PathAndQuery);
        Assert.Equal("/test", _handler.Requests[2].RequestUri?.PathAndQuery);
    }

    [Fact]
    public async Task AuthenticatedGetAsync_401_RefreshSuccess_RetriesWithNewToken()
    {
        var refreshJson = MakeRefreshJson("new-access-token", "new-refresh-token");

        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(refreshJson, System.Text.Encoding.UTF8, "application/json")
        });
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"data\":\"retried\"}", System.Text.Encoding.UTF8, "application/json")
        });

        _authState.AccessToken = "expired-token";
        _authState.RefreshToken = "valid-refresh-token";

        var result = await _apiClient.GetAsync<JsonObject>("/test");

        var retryRequest = _handler.Requests[2];
        var authHeader = retryRequest.Headers.Authorization;
        Assert.NotNull(authHeader);
        Assert.Equal("new-access-token", authHeader!.Parameter);
        Assert.Equal("retried", result["data"]?.ToString());
    }

    [Fact]
    public async Task AuthenticatedPostAsync_401_RefreshedTokenForOtherStore_DoesNotResendBody()
    {
        var storeA = Guid.NewGuid().ToString();
        var storeB = Guid.NewGuid().ToString();
        const string bodyMarker = "\"amount\":42";

        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                MakeRefreshJson(BuildStoreToken(storeB), "new-refresh-token", storeB),
                System.Text.Encoding.UTF8,
                "application/json")
        });

        _authState.AccessToken = BuildStoreToken(storeA);
        _authState.RefreshToken = "valid-refresh-token";

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => _apiClient.PostAsync<object>("/test", new { amount = 42 }));

        Assert.Single(_handler.Requests, r => r.RequestUri?.PathAndQuery == "/test");
        Assert.Single(_handler.RequestBodies, b => b?.Contains(bodyMarker) == true);
        Assert.Contains(_handler.Requests, r => r.RequestUri?.PathAndQuery == "/api/auth/refresh");
        Assert.Equal(1, _authState.LogoutCount);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Login, _navigation.NavigatedTo);
    }

    [Fact]
    public async Task AuthenticatedPostAsync_401_RefreshedTokenForSameStore_RetriesBody()
    {
        var store = Guid.NewGuid().ToString();
        const string bodyMarker = "\"amount\":42";

        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                MakeRefreshJson(BuildStoreToken(store), "new-refresh-token", store),
                System.Text.Encoding.UTF8,
                "application/json")
        });
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"data\":\"retried\"}", System.Text.Encoding.UTF8, "application/json")
        });

        _authState.AccessToken = BuildStoreToken(store);
        _authState.RefreshToken = "valid-refresh-token";

        var result = await _apiClient.PostAsync<JsonObject>("/test", new { amount = 42 });

        Assert.Equal("retried", result["data"]?.ToString());
        Assert.Equal(2, _handler.Requests.Count(r => r.RequestUri?.PathAndQuery == "/test"));
        Assert.Equal(2, _handler.RequestBodies.Count(b => b?.Contains(bodyMarker) == true));
        Assert.Equal(0, _authState.LogoutCount);
    }

    [Fact]
    public async Task AuthenticatedGetAsync_401_RefreshFails_LogoutAndRedirect()
    {
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"refresh failed\"}")
        });

        _authState.AccessToken = "expired-token";
        _authState.RefreshToken = "invalid-refresh-token";

        await Assert.ThrowsAsync<OperationCanceledException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.Equal(1, _authState.LogoutCount);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Login, _navigation.NavigatedTo);
    }

    [Fact]
    public async Task AuthenticatedGetAsync_401_RepairsWithPersistedRefreshTokenHead()
    {
        var refreshJson = MakeRefreshJson("new-access", "new-refresh");

        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(refreshJson, System.Text.Encoding.UTF8, "application/json")
        });
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"data\":\"repaired\"}", System.Text.Encoding.UTF8, "application/json")
        });

        _authState.AccessToken = "expired-token";
        _authState.RefreshToken = "stale-in-memory-refresh";
        _authState.PersistedRefreshTokenHead = "rotated-by-other-tab";

        var result = await _apiClient.GetAsync<JsonObject>("/test");

        Assert.Equal("repaired", result["data"]?.ToString());
        Assert.Equal("new-refresh", _authState.RefreshToken);
        Assert.Equal("Bearer new-access", _handler.Requests[2].Headers.Authorization?.ToString());
        Assert.Contains("rotated-by-other-tab", _handler.RequestBodies[1]);
        Assert.DoesNotContain("stale-in-memory-refresh", _handler.RequestBodies[1]);
    }

    [Fact]
    public async Task AuthenticatedGetAsync_401_NoAccessToken_DoesNotTriggerRefresh()
    {
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"unauthorized\"}")
        });

        _authState.AccessToken = null;

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.Equal(401, ex.StatusCode);
        Assert.Equal(0, _authState.LogoutCount);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task AfterSuccessfulRefresh_SubsequentRequests_UseRotatedToken()
    {
        var refreshJson = MakeRefreshJson("new-access", "new-refresh");

        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(refreshJson, System.Text.Encoding.UTF8, "application/json")
        });
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"data\":\"first\"}", System.Text.Encoding.UTF8, "application/json")
        });
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"data\":\"second\"}", System.Text.Encoding.UTF8, "application/json")
        });

        _authState.AccessToken = "expired-token";
        _authState.RefreshToken = "valid-refresh-token";

        var first = await _apiClient.GetAsync<JsonObject>("/test1");

        var second = await _apiClient.GetAsync<JsonObject>("/test2");

        Assert.Equal("first", first["data"]?.ToString());
        Assert.Equal("second", second["data"]?.ToString());
        Assert.Equal("new-access", _authState.AccessToken);

        var refreshCalls = _handler.Requests.Count(r =>
            r.RequestUri?.PathAndQuery == "/api/auth/refresh");
        Assert.Equal(1, refreshCalls);
        Assert.Equal(4, _handler.Requests.Count);
        Assert.Equal("Bearer new-access", _handler.Requests[3].Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task GetAsync_Success_ReturnsDeserializedResult()
    {
        var expected = new { id = 1, name = "test" };
        var json = JsonSerializer.Serialize(expected, _jsonOptions);
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        });

        var result = await _apiClient.GetAsync<JsonObject>("/test");

        Assert.NotNull(result);
        Assert.Equal(1, result["id"]?.GetValue<int>());
        Assert.Equal("test", result["name"]?.ToString());
    }

    [Fact]
    public async Task ApiException_ResponseBody_ContainsRawJson()
    {
        var body = "{\"error\":\"something went wrong\",\"code\":42}";
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(body)
        });

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.Equal(body, ex.ResponseBody);
    }

    [Fact]
    public async Task ApiException_WithProblemDetails_SetsMessageFromDetail()
    {
        var problemDetails = "{\"type\":\"https://errors.example.com/validation\",\"title\":\"Validation Error\",\"status\":422,\"detail\":\"The Name field is required.\"}";
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
        {
            Content = new StringContent(problemDetails, System.Text.Encoding.UTF8, "application/json")
        });

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.Equal("The Name field is required.", ex.Message);
    }

    [Fact]
    public async Task ApiException_PlainTextBody_SetsMessageFromBodyNotReasonPhrase()
    {
        const string body = "Insufficient stock for product Apple Juice 1L.";
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "text/plain")
        });

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal(body, ex.Message);
        Assert.Equal(body, ex.ResponseBody);
    }

    [Fact]
    public async Task ApiException_TryGetProblemDetails_ReturnsParsed()
    {
        var problemDetails = "{\"type\":\"https://errors.example.com/validation\",\"title\":\"Validation Error\",\"status\":422,\"detail\":\"The Name field is required.\",\"errors\":{\"Name\":[\"The Name field is required.\"]}}";
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
        {
            Content = new StringContent(problemDetails, System.Text.Encoding.UTF8, "application/json")
        });

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.True(ex.TryGetProblemDetails(out var pd));
        Assert.NotNull(pd);
        Assert.Equal("Validation Error", pd!.Title);
        Assert.Equal(422, pd.Status);
    }

    [Fact]
    public async Task ApiException_WithoutProblemDetails_TryGetProblemDetailsReturnsFalse()
    {
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("{\"error\":\"simple error\"}")
        });

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.False(ex.TryGetProblemDetails(out _));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(404)]
    [InlineData(429)]
    [InlineData(500)]
    public async Task GetRawAsync_NonSuccessStatus_ThrowsApiExceptionWithCorrectStatusCode(int statusCode)
    {
        _handler.AddResponse(new HttpResponseMessage((HttpStatusCode)statusCode)
        {
            Content = new StringContent("{\"error\":\"test error\"}")
        });

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetRawAsync("/test"));

        Assert.Equal(statusCode, ex.StatusCode);
        Assert.Contains("test error", ex.ResponseBody);
        Assert.IsNotType<InvalidOperationException>(ex);
    }

    [Fact]
    public async Task GetRawAsync_429_PreservesRetryAfterHeader()
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Content = new StringContent("{\"error\":\"too many\"}")
        };
        response.Headers.Add("Retry-After", "42");
        _handler.AddResponse(response);

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetRawAsync("/test"));

        Assert.Equal(429, ex.StatusCode);
        Assert.Equal("42", ex.RetryAfter);
    }

    [Fact]
    public async Task GetRawAsync_429_SurfacesErrorBodyTextAsMessage()
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Content = new StringContent("{\"error\":\"Demasiados intentos. Intentá nuevamente en 15 minutos\",\"retryAfter\":900}", System.Text.Encoding.UTF8, "application/json")
        };
        response.Headers.Add("Retry-After", "900");
        _handler.AddResponse(response);

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetRawAsync("/test"));

        Assert.Equal(429, ex.StatusCode);
        Assert.Equal("Demasiados intentos. Intentá nuevamente en 15 minutos", ex.Message);
        Assert.Equal("900", ex.RetryAfter);
    }

    [Fact]
    public async Task PostRawAsync_NonSuccessStatus_ThrowsApiExceptionNotInvalidOperationException()
    {
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new StringContent("{\"error\":\"server error\"}")
        });

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.PostRawAsync("/test", new { name = "x" }));

        Assert.Equal(500, ex.StatusCode);
        Assert.IsNotType<InvalidOperationException>(ex);
    }

    [Fact]
    public async Task GetRawAsync_Success_ReturnsBytes()
    {
        var bytes = new byte[] { 0x25, 0x50, 0x44, 0x46 };
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(bytes)
        });

        var result = await _apiClient.GetRawAsync("/test");

        Assert.Equal(bytes, result);
    }

    [Fact]
    public async Task GetRawAsync_401_RefreshSuccess_RetriesWithNewToken()
    {
        var refreshJson = MakeRefreshJson("new-access-token", "new-refresh-token");
        var pdfBytes = new byte[] { 0x25, 0x50, 0x44, 0x46 };

        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(refreshJson, System.Text.Encoding.UTF8, "application/json")
        });
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(pdfBytes)
        });

        _authState.AccessToken = "expired-token";
        _authState.RefreshToken = "valid-refresh-token";

        var result = await _apiClient.GetRawAsync("/test");

        Assert.Equal(pdfBytes, result);
        Assert.Equal(3, _handler.Requests.Count);
        Assert.Equal("/api/auth/refresh", _handler.Requests[1].RequestUri?.PathAndQuery);
    }

    [Fact]
    public async Task GetRawAsync_401_RefreshFails_LogoutAndRedirect()
    {
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"refresh failed\"}")
        });

        _authState.AccessToken = "expired-token";
        _authState.RefreshToken = "invalid-refresh-token";

        await Assert.ThrowsAsync<OperationCanceledException>(() => _apiClient.GetRawAsync("/test"));

        Assert.Equal(1, _authState.LogoutCount);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Login, _navigation.NavigatedTo);
    }

    [Fact]
    public async Task GetRawAsync_401_RefreshSuccessButRetry401_LogoutAndRedirect()
    {
        var refreshJson = MakeRefreshJson("new-access-token", "new-refresh-token");

        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(refreshJson, System.Text.Encoding.UTF8, "application/json")
        });
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"still unauthorized\"}")
        });

        _authState.AccessToken = "expired-token";
        _authState.RefreshToken = "valid-refresh-token";

        await Assert.ThrowsAsync<OperationCanceledException>(() => _apiClient.GetRawAsync("/test"));

        Assert.Null(_authState.AccessToken);
        Assert.Null(_authState.RefreshToken);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Login, _navigation.NavigatedTo);
        Assert.Equal(3, _handler.Requests.Count);
    }

    [Fact]
    public async Task GetAsync_401_RefreshSuccessButRetry401_LogoutAndRedirect()
    {
        var refreshJson = MakeRefreshJson("new-access-token", "new-refresh-token");

        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(refreshJson, System.Text.Encoding.UTF8, "application/json")
        });
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"still unauthorized\"}")
        });

        _authState.AccessToken = "expired-token";
        _authState.RefreshToken = "valid-refresh-token";

        await Assert.ThrowsAsync<OperationCanceledException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.Null(_authState.AccessToken);
        Assert.Null(_authState.RefreshToken);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Login, _navigation.NavigatedTo);
    }

    [Fact]
    public async Task Concurrent401s_SingleRefreshCall_AllRetriesUseNewToken()
    {
        var routingHandler = new RoutingHttpMessageHandler();
        var refreshCalls = 0;

        routingHandler.Route[(HttpMethod.Post, "/api/auth/refresh")] = _ =>
        {
            Interlocked.Increment(ref refreshCalls);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    MakeRefreshJson("new-access-token", "new-refresh-token"),
                    System.Text.Encoding.UTF8,
                    "application/json")
            };
        };
        routingHandler.Route[(HttpMethod.Get, "/test")] = request =>
        {
            var authorized = request.Headers.Authorization?.Parameter == "new-access-token";
            return new HttpResponseMessage(authorized ? HttpStatusCode.OK : HttpStatusCode.Unauthorized)
            {
                Content = new StringContent(authorized ? "{\"data\":\"ok\"}" : "{\"error\":\"unauthorized\"}")
            };
        };

        var localHandlerHttpClient = new HttpClient(routingHandler) { BaseAddress = new Uri("http://localhost/") };
        _authState.AccessToken = "expired-token";
        _authState.RefreshToken = "valid-refresh-token";

        var tokenManager = new TokenManager(localHandlerHttpClient, _serviceProvider, _jsonOptions, new FakeCrossTabLock());
        var client = new ApiClient(localHandlerHttpClient, _jsonOptions, _authState, _navigation, tokenManager);

        var results = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => client.GetAsync<JsonObject>("/test")));

        Assert.All(results, r => Assert.Equal("ok", r["data"]?.ToString()));
        Assert.Equal(1, refreshCalls);
        Assert.Equal("new-access-token", _authState.AccessToken);
        Assert.Equal("new-refresh-token", _authState.RefreshToken);
    }

    private string MakeRefreshJson(string accessToken, string refreshToken, string? storeId = null)
    {
        var obj = new
        {
            accessToken,
            refreshToken,
            user = new
            {
                id = _testUser.Id.ToString(),
                storeId,
                username = _testUser.Username,
                fullName = _testUser.FullName,
                role = _testUser.Role
            }
        };
        return JsonSerializer.Serialize(obj);
    }

    private static string BuildStoreToken(string storeId)
    {
        var header = Base64UrlEncode("{\"alg\":\"none\",\"typ\":\"JWT\"}");
        var payload = Base64UrlEncode($"{{\"StoreId\":\"{storeId}\"}}");
        return $"{header}.{payload}.signature";
    }

    private static string Base64UrlEncode(string value) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(value))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new();
        private readonly object _lock = new();

        public List<HttpRequestMessage> Requests { get; } = new();

        public List<string?> RequestBodies { get; } = new();

        public int ResponseCount => _responses.Count;

        public void AddResponse(HttpResponseMessage response)
        {
            lock (_lock) { _responses.Enqueue(response); }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            RequestBodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
            lock (_lock)
            {
                return _responses.Count > 0 ? _responses.Dequeue() : new HttpResponseMessage(HttpStatusCode.OK);
            }
        }
    }

    private class TestAuthState : IAuthState, IAuthStateTokenMutator
    {
        public UserDto? User { get; set; }
        public string? AccessToken { get; set; }
        public string? RefreshToken { get; set; }
        public string? StoreId { get; set; }
        public bool IsAuthenticated => !string.IsNullOrEmpty(AccessToken);
        public bool IsManager => User?.Role == "Manager";
        public int LogoutCount { get; private set; }

        public string? PersistedRefreshTokenHead { get; set; }

        void IAuthStateTokenMutator.SetTokens(string? accessToken, string? refreshToken)
        {
            AccessToken = accessToken;
            RefreshToken = refreshToken;
        }

        public event Action? OnChange;
        public event Action? OnRefreshNeeded;

        public Task InitializeAsync() => Task.CompletedTask;
        public Task LoginWithResponseAsync(LoginResponse response) => Task.CompletedTask;
        public Task Logout() { AccessToken = null; RefreshToken = null; LogoutCount++; return Task.CompletedTask; }
        public void ScheduleRefresh(TimeSpan delay) { }
        public void CancelRefresh() { }
        public Task<string?> GetPersistedRefreshTokenAsync()
            => Task.FromResult(PersistedRefreshTokenHead ?? RefreshToken);
        public Task PersistRefreshTokenAsync(string refreshToken)
        {
            RefreshToken = refreshToken;
            PersistedRefreshTokenHead = refreshToken;
            return Task.CompletedTask;
        }
        public TimeSpan GetRefreshDelay() => TimeSpan.FromMinutes(30);
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private class RoutingHttpMessageHandler : HttpMessageHandler
    {
        public Dictionary<(HttpMethod, string), Func<HttpRequestMessage, HttpResponseMessage>> Route { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var key = (request.Method, request.RequestUri?.PathAndQuery ?? string.Empty);
            return Task.FromResult(Route.TryGetValue(key, out var factory)
                ? factory(request)
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private class TestNavigationManager : NavigationManager
    {
        public string? NavigatedTo { get; private set; }

        public TestNavigationManager()
        {
            Initialize("http://localhost/", "http://localhost/");
        }

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            NavigatedTo = uri;
        }
    }
}
