using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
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

    public static TimeSpan DefaultTimeout =>
        Environment.GetEnvironmentVariable("CI") is not null
            ? TimeSpan.FromMinutes(5)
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
            .WaitAsync(DefaultTimeout);

        // The AppHost gives Postgres a named data volume (WithDataVolume) so local
        // dev keeps its data. Under the test builder that name is stable across
        // runs on the same agent, so seeded stock (e.g. "Leche Entera 1L") was
        // consumed run after run until storefront search and checkout tests
        // failed. Strip volume mounts so every E2E run starts from a fresh seed.
        foreach (var resource in appHost.Resources)
        {
            var volumes = resource.Annotations
                .OfType<ContainerMountAnnotation>()
                .Where(m => m.Type == ContainerMountType.Volume)
                .ToList();
            foreach (var volume in volumes)
            {
                resource.Annotations.Remove(volume);
            }
        }

        var app = await appHost.BuildAsync().WaitAsync(DefaultTimeout);
        await app.StartAsync().WaitAsync(DefaultTimeout);

        await app.ResourceNotifications
            .WaitForResourceHealthyAsync("pos", CancellationToken.None)
            .WaitAsync(DefaultTimeout);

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
