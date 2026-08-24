using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArggonStores.Shared;

namespace ArggonStores.Web.Tests.Services;

public class ApiClientTest
{
    private readonly MockHttpMessageHandler _handler;
    private readonly HttpClient _httpClient;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly Mock<IAuthState> _authState;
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
        _authState = new Mock<IAuthState>();
        _navigation = new TestNavigationManager();
        _apiClient = new ApiClient(_httpClient, _jsonOptions, _authState.Object, _navigation);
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
    public async Task GetAsync_401_NoAccessToken_ThrowsApiException()
    {
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"unauthorized\"}")
        });

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.Equal(401, ex.StatusCode);
        _authState.Verify(a => a.Logout(), Times.Never);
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
        _authState.Verify(a => a.Logout(), Times.Never);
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

        _authState.Setup(a => a.AccessToken).Returns("expired-token");
        _authState.Setup(a => a.RefreshToken).Returns("valid-refresh-token");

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

        _authState.SetupProperty(a => a.AccessToken, "expired-token");
        _authState.SetupProperty(a => a.RefreshToken, "valid-refresh-token");
        _authState.Setup(a => a.PersistRefreshTokenAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        _authState.Setup(a => a.GetRefreshDelay()).Returns(TimeSpan.FromMinutes(30));
        _authState.Setup(a => a.ScheduleRefresh(It.IsAny<TimeSpan>()));

        var result = await _apiClient.GetAsync<JsonObject>("/test");

        var retryRequest = _handler.Requests[2];
        var authHeader = retryRequest.Headers.Authorization;
        Assert.NotNull(authHeader);
        Assert.Equal("new-access-token", authHeader!.Parameter);
    }

    [Fact]
    public async Task AuthenticatedGetAsync_401_RefreshFails_LogoutAndRedirect()
    {
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"refresh failed\"}")
        });

        _authState.Setup(a => a.AccessToken).Returns("expired-token");
        _authState.Setup(a => a.RefreshToken).Returns("invalid-refresh-token");
        _authState.Setup(a => a.Logout()).Returns(Task.CompletedTask);

        await Assert.ThrowsAsync<OperationCanceledException>(() => _apiClient.GetAsync<object>("/test"));

        _authState.Verify(a => a.Logout(), Times.Once);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Login, _navigation.NavigatedTo);
    }

    [Fact]
    public async Task AuthenticatedGetAsync_401_NoAccessToken_DoesNotTriggerRefresh()
    {
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"unauthorized\"}")
        });

        _authState.Setup(a => a.AccessToken).Returns((string?)null);

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetAsync<object>("/test"));

        Assert.Equal(401, ex.StatusCode);
        _authState.Verify(a => a.Logout(), Times.Never);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task AfterSuccessfulRefresh_SecondRequest_SkipsRefresh()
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
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        _handler.AddResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"data\":\"second\"}", System.Text.Encoding.UTF8, "application/json")
        });

        var testAuth = new TestAuthState { AccessToken = "expired-token", RefreshToken = "valid-refresh-token" };
        var client = new ApiClient(_httpClient, _jsonOptions, testAuth, _navigation);

        var first = await client.GetAsync<JsonObject>("/test1");

        var second = await client.GetAsync<JsonObject>("/test2");

        Assert.Equal("first", first["data"]?.ToString());
        Assert.Equal("second", second["data"]?.ToString());

        var refreshCalls = _handler.Requests.Count(r =>
            r.RequestUri?.PathAndQuery == "/api/auth/refresh");
        Assert.Equal(1, refreshCalls);
        var totalRequests = _handler.Requests.Count;
        Assert.Equal(5, totalRequests);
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
            Content = new StringContent("{\"error\":\"Demasiados intentos. Intente nuevamente en 15 minutos\",\"retryAfter\":900}", System.Text.Encoding.UTF8, "application/json")
        };
        response.Headers.Add("Retry-After", "900");
        _handler.AddResponse(response);

        var ex = await Assert.ThrowsAsync<ApiException>(() => _apiClient.GetRawAsync("/test"));

        Assert.Equal(429, ex.StatusCode);
        Assert.Equal("Demasiados intentos. Intente nuevamente en 15 minutos", ex.Message);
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

        _authState.SetupProperty(a => a.AccessToken, "expired-token");
        _authState.SetupProperty(a => a.RefreshToken, "valid-refresh-token");
        _authState.Setup(a => a.PersistRefreshTokenAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        _authState.Setup(a => a.GetRefreshDelay()).Returns(TimeSpan.FromMinutes(30));
        _authState.Setup(a => a.ScheduleRefresh(It.IsAny<TimeSpan>()));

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

        _authState.Setup(a => a.AccessToken).Returns("expired-token");
        _authState.Setup(a => a.RefreshToken).Returns("invalid-refresh-token");
        _authState.Setup(a => a.Logout()).Returns(Task.CompletedTask);

        await Assert.ThrowsAsync<OperationCanceledException>(() => _apiClient.GetRawAsync("/test"));

        _authState.Verify(a => a.Logout(), Times.Once);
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

        _authState.SetupProperty(a => a.AccessToken, "expired-token");
        _authState.SetupProperty(a => a.RefreshToken, "valid-refresh-token");
        _authState.Setup(a => a.PersistRefreshTokenAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        _authState.Setup(a => a.GetRefreshDelay()).Returns(TimeSpan.FromMinutes(30));
        _authState.Setup(a => a.ScheduleRefresh(It.IsAny<TimeSpan>()));
        _authState.Setup(a => a.Logout()).Returns(Task.CompletedTask);

        await Assert.ThrowsAsync<OperationCanceledException>(() => _apiClient.GetRawAsync("/test"));

        _authState.Verify(a => a.Logout(), Times.Once);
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

        _authState.SetupProperty(a => a.AccessToken, "expired-token");
        _authState.SetupProperty(a => a.RefreshToken, "valid-refresh-token");
        _authState.Setup(a => a.PersistRefreshTokenAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        _authState.Setup(a => a.GetRefreshDelay()).Returns(TimeSpan.FromMinutes(30));
        _authState.Setup(a => a.ScheduleRefresh(It.IsAny<TimeSpan>()));
        _authState.Setup(a => a.Logout()).Returns(Task.CompletedTask);

        await Assert.ThrowsAsync<OperationCanceledException>(() => _apiClient.GetAsync<object>("/test"));

        _authState.Verify(a => a.Logout(), Times.Once);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Login, _navigation.NavigatedTo);
    }

    private string MakeRefreshJson(string accessToken, string refreshToken)
    {
        var obj = new
        {
            accessToken,
            refreshToken,
            user = new
            {
                id = _testUser.Id.ToString(),
                storeId = (string?)null,
                username = _testUser.Username,
                fullName = _testUser.FullName,
                role = _testUser.Role
            }
        };
        return JsonSerializer.Serialize(obj);
    }

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new();
        private readonly object _lock = new();

        public List<HttpRequestMessage> Requests { get; } = new();
        public int ResponseCount => _responses.Count;

        public void AddResponse(HttpResponseMessage response)
        {
            lock (_lock) { _responses.Enqueue(response); }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_lock)
            {
                Requests.Add(request);
                return Task.FromResult(_responses.Count > 0 ? _responses.Dequeue() : new HttpResponseMessage(HttpStatusCode.OK));
            }
        }
    }

    private class TestAuthState : IAuthState
    {
        public UserDto? User { get; set; }
        public string? AccessToken { get; set; }
        public string? RefreshToken { get; set; }
        public string? StoreId { get; set; }
        public bool IsAuthenticated => !string.IsNullOrEmpty(AccessToken);
        public bool IsManager => User?.Role == "Manager";

        public event Action? OnChange;
        public event Action? OnRefreshNeeded;

        public Task InitializeAsync() => Task.CompletedTask;
        public Task LoginWithResponseAsync(LoginResponse response) => Task.CompletedTask;
        public Task Logout() { AccessToken = null; RefreshToken = null; return Task.CompletedTask; }
        public void ScheduleRefresh(TimeSpan delay) { }
        public void CancelRefresh() { }
        public Task PersistRefreshTokenAsync(string refreshToken) { RefreshToken = refreshToken; return Task.CompletedTask; }
        public TimeSpan GetRefreshDelay() => TimeSpan.FromMinutes(30);
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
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
