using Aspire.Hosting;
using Aspire.Hosting.Testing;

namespace ArggonStores.E2E.Tests;

public sealed class E2EAppHostFixture : IAsyncLifetime
{
    private DistributedApplication? _app;
    private HttpClient? _apiClient;
    private string? _posBaseUrl;

    public DistributedApplication App =>
        _app ?? throw new InvalidOperationException("The AppHost has not been started.");

    public string PosBaseUrl => _posBaseUrl ??= App.GetEndpoint("pos").ToString();

    public HttpClient ApiClient => _apiClient ??= App.CreateHttpClient("api");

    // task-e2e-split-startup-and-assert-timeouts: two budgets instead of one.
    // StartupTimeout covers environment-bound waits — AppHost build/start, the
    // pos resource turning healthy, and the WASM runtime boot in the browser —
    // and stays long in CI (cold containers, cold runtime download).
    public static TimeSpan StartupTimeout =>
        Environment.GetEnvironmentVariable("CI") is not null
            ? TimeSpan.FromMinutes(5)
            : TimeSpan.FromSeconds(30);

    // AssertionTimeout bounds every Playwright Expect / WaitFor and every polling
    // deadline once the app is up, so a real assertion failure in CI fails in
    // ~30 s instead of burning the 5 min startup budget. Override with
    // E2E_ASSERTION_TIMEOUT_SECONDS (positive integer) for slow local boxes.
    public static TimeSpan AssertionTimeout =>
        int.TryParse(Environment.GetEnvironmentVariable("E2E_ASSERTION_TIMEOUT_SECONDS"), out var seconds) && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.FromSeconds(30);

    public async Task InitializeAsync()
    {
        var appHost = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.AppHost>(
            [
                "Parameters:jwt-secret=e2e-test-secret-0123456789-abcdefghijklmnop",
                "Parameters:seed-default-username=admin",
                "Parameters:seed-default-password=admin123",
                "Parameters:seed-default-role=Manager",
                "Parameters:db-automigrate=true",
                "Parameters:db-seeddata=true",
                "Parameters:mercadopago-client-id=e2e-test-client-id",
                "Parameters:mercadopago-client-secret=e2e-test-client-secret",
                "Parameters:mercadopago-redirect-uri=http://localhost:8080/inventory/store-settings",
                "Parameters:mercadopago-platform-access-token=e2e-test-platform-token",
                "Parameters:mercadopago-global-fallback=false",
                "Parameters:mercadopago-webhook-secret=e2e-test-webhook-secret",
                "Parameters:pos-origin=http://localhost:8080",
            ])
            .WaitAsync(StartupTimeout);

        var app = await appHost.BuildAsync().WaitAsync(StartupTimeout);
        await app.StartAsync().WaitAsync(StartupTimeout);

        await app.ResourceNotifications
            .WaitForResourceHealthyAsync("pos", CancellationToken.None)
            .WaitAsync(StartupTimeout);

        _app = app;
    }

    public async Task DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
            _app = null;
        }

        _apiClient?.Dispose();
        _apiClient = null;
    }
}
