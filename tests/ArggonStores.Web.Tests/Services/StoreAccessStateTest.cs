using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Services;

public class StoreAccessStateTest
{
    [Fact]
    public void BillingCta_PointsAtSubscriptionFacturacion()
    {
        var state = new StoreAccessState(Mock.Of<IApiClient>(), MockAuth(false));
        Assert.Equal("/inventory/subscription", StoreAccessState.DefaultBillingCtaHref);
        Assert.Equal("/inventory/subscription", state.BillingCtaHref);
        Assert.Equal("Ir a Facturación", state.BillingCtaLabel);
    }

    [Fact]
    public async Task L3_EnsureLoaded_Failure_DoesNotMarkLoaded_AndAllowsRetry()
    {
        AlwaysThrowApi.Calls = 0;
        var state = new StoreAccessState(new AlwaysThrowApi(), MockAuth(true));
        await state.EnsureLoadedAsync();
        Assert.False(state.Loaded);
        await state.EnsureLoadedAsync();
        Assert.False(state.Loaded);
        Assert.Equal(2, AlwaysThrowApi.Calls);
    }

    [Theory]
    [InlineData("Suspended", null, "error", "alert", "block", "no está visible")]
    [InlineData("Cancelled", null, "error", "alert", "cancel", "cancelada")]
    [InlineData("ReadOnly", null, "error", "status", "lock", "solo lectura")]
    [InlineData("PastDue", null, "warning", "status", "warning", "pago pendiente")]
    [InlineData("AwaitingPaymentMethod", "BillingOnly", "warning", "status", "warning", "exportación")]
    [InlineData("AwaitingPaymentMethod", "EndOfTrialGrace", "warning", "status", "warning", "medio de pago")]
    public void Banner_CopySeverityIcon_MatchDesigner(
        string status, string? mode, string severity, string role, string icon, string snippet)
    {
        var state = new StoreAccessState(Mock.Of<IApiClient>(), MockAuth(false));
        Set(state, "SubscriptionsEnabled", true);
        Set(state, "Status", status);
        Set(state, "AccessMode", mode);

        Assert.True(state.ShowAccessBanner);
        Assert.Equal(severity, state.BannerSeverity);
        Assert.Equal(role, state.BannerRole);
        Assert.Equal(icon, state.BannerIcon);
        Assert.Contains(snippet, state.BannerText, StringComparison.OrdinalIgnoreCase);
        // English "export" as a standalone token is banned; Spanish exportar/exportación are fine.
        Assert.DoesNotMatch(@"\bexport\b", state.BannerText);
    }

    [Fact]
    public async Task EnsureLoaded_AppliesCaps_AndNotifiesOnChange()
    {
        var api = new ScriptedAccessApi(AccessJson(canCreatePosSale: true, status: "Active"));
        var state = new StoreAccessState(api, MockAuth(true));
        var notifies = 0;
        state.OnChange += () => notifies++;

        await state.EnsureLoadedAsync();

        Assert.True(state.Loaded);
        Assert.True(state.CanCreatePosSale);
        Assert.Equal("Active", state.Status);
        Assert.Equal(1, api.AccessCalls);
        Assert.Equal(1, notifies);
    }

    [Fact]
    public async Task Invalidate_ThenEnsureLoaded_ReloadsCaps_WithoutFullPageReload()
    {
        var api = new ScriptedAccessApi(
            AccessJson(canCreatePosSale: true, status: "Active"),
            AccessJson(canCreatePosSale: false, status: "ReadOnly"));
        var state = new StoreAccessState(api, MockAuth(true));
        var statuses = new List<string?>();
        state.OnChange += () => statuses.Add(state.Status);

        await state.EnsureLoadedAsync();
        Assert.True(state.CanCreatePosSale);

        state.Invalidate();
        Assert.False(state.Loaded);

        await state.EnsureLoadedAsync();

        Assert.True(state.Loaded);
        Assert.False(state.CanCreatePosSale);
        Assert.Equal("ReadOnly", state.Status);
        Assert.Equal(2, api.AccessCalls);
        Assert.Equal(new[] { "Active", "ReadOnly" }, statuses);
    }

    [Fact]
    public async Task RefreshAfterAccessDenied_SingleFlights_ConcurrentCallers()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var api = new ScriptedAccessApi(
            AccessJson(canCreatePosSale: false, status: "ReadOnly"),
            holdFirstAccessUntil: gate.Task);
        var state = new StoreAccessState(api, MockAuth(true));

        // Seed an unrestricted snapshot so we can observe the flip.
        Set(state, "CanCreatePosSale", true);
        Set(state, "Status", "Active");

        var t1 = state.RefreshAfterAccessDeniedAsync();
        var t2 = state.RefreshAfterAccessDeniedAsync();
        var t3 = state.RefreshAfterAccessDeniedAsync();

        // Still held — only one HTTP call should be in flight.
        await Task.Delay(50);
        Assert.Equal(1, api.AccessCalls);

        gate.SetResult();
        await Task.WhenAll(t1, t2, t3);

        Assert.Equal(1, api.AccessCalls);
        Assert.True(state.Loaded);
        Assert.False(state.CanCreatePosSale);
        Assert.Equal("ReadOnly", state.Status);
    }

    [Fact]
    public async Task EnsureLoaded_Concurrent_DoesNotStorm()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var api = new ScriptedAccessApi(
            AccessJson(canCreatePosSale: true, status: "Active"),
            holdFirstAccessUntil: gate.Task);
        var state = new StoreAccessState(api, MockAuth(true));

        var tasks = Enumerable.Range(0, 8).Select(_ => state.EnsureLoadedAsync()).ToArray();
        await Task.Delay(50);
        Assert.Equal(1, api.AccessCalls);
        gate.SetResult();
        await Task.WhenAll(tasks);
        Assert.Equal(1, api.AccessCalls);
        Assert.True(state.Loaded);
    }

    [Fact]
    public async Task ApiClient_403StoreAccessDenied_InvalidatesAndReloadsCaps_Once()
    {
        var accessBodies = new ConcurrentQueue<string>();
        accessBodies.Enqueue(AccessJson(canCreatePosSale: true, status: "Active"));
        accessBodies.Enqueue(AccessJson(canCreatePosSale: false, status: "ReadOnly"));

        var handler = new QueueHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath.Contains("/api/billing/access", StringComparison.OrdinalIgnoreCase))
            {
                if (!accessBodies.TryDequeue(out var body))
                    body = AccessJson(canCreatePosSale: false, status: "ReadOnly");
                return Json(HttpStatusCode.OK, body);
            }

            // Mutate denied mid-session.
            return Json(HttpStatusCode.Forbidden, """
                {"type":"about:blank","title":"store_access_denied","status":403,"code":"store_access_denied","deniedCapability":"MutateCatalog"}
                """);
        });

        var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.IsAuthenticated).Returns(true);
        auth.SetupGet(a => a.AccessToken).Returns("tok");

        // Build the scope graph the same way Program.cs does (scoped), breaking the
        // ApiClient ↔ StoreAccessState cycle via IServiceProvider resolution at 403 time.
        var services = new ServiceCollection();
        services.AddSingleton(json);
        services.AddSingleton(auth.Object);
        services.AddSingleton<NavigationManager>(new TestNavigationManager());
        services.AddSingleton(Mock.Of<ITokenManager>());
        services.AddSingleton<HttpClient>(http);
        services.AddScoped<IApiClient, ApiClient>();
        services.AddScoped<IStoreAccessState, StoreAccessState>();
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;

        var api = sp.GetRequiredService<IApiClient>();
        var state = sp.GetRequiredService<IStoreAccessState>();

        await state.EnsureLoadedAsync();
        Assert.True(state.CanCreatePosSale);
        Assert.Equal(1, handler.AccessGets);

        var notifies = 0;
        state.OnChange += () => notifies++;

        var ex = await Assert.ThrowsAsync<ApiException>(() => api.PutAsync<object>("/api/products/1", new { name = "x" }));
        Assert.Equal(403, ex.StatusCode);
        Assert.True(ApiClient.IsStoreAccessDenied(ex));

        Assert.False(state.CanCreatePosSale);
        Assert.Equal("ReadOnly", state.Status);
        Assert.Equal(2, handler.AccessGets); // initial + one refresh, no storm
        Assert.Equal(1, notifies);
    }

    [Fact]
    public async Task ApiClient_403StoreAccessDenied_OnAccessEndpoint_DoesNotRecurse()
    {
        var handler = new QueueHandler(_ =>
            Json(HttpStatusCode.Forbidden, """
                {"type":"about:blank","title":"store_access_denied","status":403,"code":"store_access_denied"}
                """));

        var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.IsAuthenticated).Returns(true);
        auth.SetupGet(a => a.AccessToken).Returns("tok");

        var services = new ServiceCollection();
        services.AddSingleton(json);
        services.AddSingleton(auth.Object);
        services.AddSingleton<NavigationManager>(new TestNavigationManager());
        services.AddSingleton(Mock.Of<ITokenManager>());
        services.AddSingleton<HttpClient>(http);
        services.AddScoped<IApiClient, ApiClient>();
        services.AddScoped<IStoreAccessState, StoreAccessState>();
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<IStoreAccessState>();

        await state.EnsureLoadedAsync();
        Assert.False(state.Loaded);
        // Access GET itself 403'd — must not loop (one attempt only).
        Assert.Equal(1, handler.AccessGets);
    }

    [Fact]
    public void IsStoreAccessDenied_Requires403AndCodeOrTitle()
    {
        var denied = new ApiException(403, """{"title":"store_access_denied","status":403,"code":"store_access_denied"}""", "Forbidden");
        Assert.True(ApiClient.IsStoreAccessDenied(denied));

        var other403 = new ApiException(403, """{"title":"forbidden","status":403,"code":"other"}""", "Forbidden");
        Assert.False(ApiClient.IsStoreAccessDenied(other403));

        var not403 = new ApiException(400, """{"title":"store_access_denied","code":"store_access_denied"}""", "Bad Request");
        Assert.False(ApiClient.IsStoreAccessDenied(not403));
    }

    private static string AccessJson(bool canCreatePosSale, string status) =>
        $$"""
        {
          "subscriptionsEnabled": true,
          "status": "{{status}}",
          "accessMode": null,
          "capabilities": {
            "canBrowseStorefront": true,
            "canMutateCatalog": {{(canCreatePosSale ? "true" : "false")}},
            "canCreatePosSale": {{(canCreatePosSale ? "true" : "false")}},
            "canUseBilling": true,
            "canUseSupport": true,
            "canExport": true,
            "canStaffCashierLogin": {{(canCreatePosSale ? "true" : "false")}}
          }
        }
        """;

    private static HttpResponseMessage Json(HttpStatusCode code, string body) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static IAuthState MockAuth(bool authed)
    {
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.IsAuthenticated).Returns(authed);
        return auth.Object;
    }

    private static void Set(object target, string name, object? value)
    {
        var prop = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public)
            ?? throw new InvalidOperationException(name);
        prop.SetValue(target, value);
    }

    private sealed class AlwaysThrowApi : IApiClient
    {
        public static int Calls;
        public AlwaysThrowApi() => Calls = 0;
        public void Dispose() { }
        public Task<T> GetAsync<T>(string url, CancellationToken ct = default)
        {
            Calls++;
            throw new HttpRequestException("boom");
        }
        public Task<T> PostAsync<T>(string url, object body, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PutAsync<T>(string url, object body, CancellationToken ct = default) => throw new NotImplementedException();
        public Task DeleteAsync(string url, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PublicGetAsync<T>(string url, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PublicPostAsync<T>(string url, object body, CancellationToken ct = default) => throw new NotImplementedException();
        public Task PublicDeleteAsync(string url, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PublicGetWithHeadersAsync<T>(string url, Dictionary<string, string> headers, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PublicPostWithHeadersAsync<T>(string url, object body, Dictionary<string, string> headers, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<byte[]> GetRawAsync(string url, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<byte[]> PostRawAsync(string url, object body, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class ScriptedAccessApi : IApiClient
    {
        private readonly Queue<string> _bodies;
        private readonly Task? _holdFirst;
        private int _started;

        public int AccessCalls { get; private set; }

        public ScriptedAccessApi(params string[] bodies) : this(bodies, null) { }

        public ScriptedAccessApi(string body, Task? holdFirstAccessUntil)
            : this(new[] { body }, holdFirstAccessUntil) { }

        public ScriptedAccessApi(string first, string second)
            : this(new[] { first, second }, null) { }

        private ScriptedAccessApi(IEnumerable<string> bodies, Task? holdFirstAccessUntil)
        {
            _bodies = new Queue<string>(bodies);
            _holdFirst = holdFirstAccessUntil;
        }

        public void Dispose() { }

        public async Task<T> GetAsync<T>(string url, CancellationToken ct = default)
        {
            if (!url.Contains("/api/billing/access", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(url);

            var order = Interlocked.Increment(ref _started);
            AccessCalls++;
            if (order == 1 && _holdFirst is not null)
                await _holdFirst.WaitAsync(ct);

            if (_bodies.Count == 0)
                throw new InvalidOperationException("no scripted access body left");

            var json = _bodies.Dequeue();
            return JsonSerializer.Deserialize<T>(json, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            })!;
        }

        public Task<T> PostAsync<T>(string url, object body, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PutAsync<T>(string url, object body, CancellationToken ct = default) => throw new NotImplementedException();
        public Task DeleteAsync(string url, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PublicGetAsync<T>(string url, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PublicPostAsync<T>(string url, object body, CancellationToken ct = default) => throw new NotImplementedException();
        public Task PublicDeleteAsync(string url, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PublicGetWithHeadersAsync<T>(string url, Dictionary<string, string> headers, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PublicPostWithHeadersAsync<T>(string url, object body, Dictionary<string, string> headers, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<byte[]> GetRawAsync(string url, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<byte[]> PostRawAsync(string url, object body, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class QueueHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public int AccessGets { get; private set; }

        public QueueHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.Contains("/api/billing/access", StringComparison.OrdinalIgnoreCase))
                AccessGets++;
            return Task.FromResult(_responder(request));
        }
    }

    private sealed class TestNavigationManager : NavigationManager
    {
        public TestNavigationManager() => Initialize("http://localhost/", "http://localhost/");
        protected override void NavigateToCore(string uri, bool forceLoad) { }
    }
}
