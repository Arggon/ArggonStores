using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Common;
using ArggonStores.Application.Federation;
using ArggonStores.Application.Marketplace;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Extensions;
using ArggonStores.Infrastructure.Federation;
using ArggonStores.Shared.Federation;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Federation;

public sealed class FederationTests
{
    [Theory]
    [InlineData("https://tienda.ejemplo.com/storefront/almacen", false, true)]
    [InlineData("http://tienda.ejemplo.com/storefront/almacen", false, false)]
    [InlineData("https://localhost/storefront/almacen", false, false)]
    [InlineData("https://127.0.0.1/storefront/almacen", false, false)]
    [InlineData("https://192.168.1.10/storefront/almacen", false, false)]
    [InlineData("https://10.0.0.5/storefront/almacen", false, false)]
    [InlineData("https://user:pass@tienda.ejemplo.com", false, false)]
    [InlineData("http://localhost:8080/storefront/almacen", true, true)]
    public void FederatedUrlValidator_EnforcesHttpsAndPublicHost(string url, bool allowPrivate, bool expectedValid)
    {
        var valid = FederatedUrlValidator.TryValidateStorefrontUrl(url, allowPrivate, out var normalized, out _);

        Assert.Equal(expectedValid, valid);
        if (expectedValid)
            Assert.False(string.IsNullOrWhiteSpace(normalized));
    }

    [Fact]
    public void DeploymentModePolicy_SelfHosted_DisablesMarketplace_KeepsStorefrontEnabled()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Deployment:Mode"] = "SelfHosted"
            })
            .Build();

        var policy = new ConfiguredDeploymentModePolicy(config);

        Assert.Equal(DeploymentMode.SelfHosted, policy.Mode);
        Assert.False(policy.IsMarketplaceEnabled);
        Assert.True(policy.IsStorefrontEnabled);
    }

    [Fact]
    public async Task SelfHostedApi_FeaturesAndMarketplaceGuard_ExposeCorrectContract()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=unused;Username=unused;Password=unused",
                        ["Deployment:Mode"] = "SelfHosted"
                    });
                });
            });
        using var client = factory.CreateClient();

        var featuresResponse = await client.GetAsync("/api/config/features");
        Assert.Equal(HttpStatusCode.OK, featuresResponse.StatusCode);
        var features = await featuresResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(features.GetProperty("marketplaceEnabled").GetBoolean());
        Assert.True(features.GetProperty("storefrontEnabled").GetBoolean());
        Assert.Equal("SelfHosted", features.GetProperty("deploymentMode").GetString());

        var searchResponse = await client.GetAsync("/api/marketplace/search?query=leche");
        Assert.Equal(HttpStatusCode.NotFound, searchResponse.StatusCode);

        var registerResponse = await client.PostAsJsonAsync("/api/federation/register", new RegisterFederatedStoreRequest
        {
            StoreName = "Almacén Sur",
            Subdomain = "almacen-sur",
            PublicStorefrontUrl = "https://sur.ejemplo.com/storefront/almacen-sur",
            Address = "Av. Mitre 100"
        });
        Assert.Equal(HttpStatusCode.NotFound, registerResponse.StatusCode);
    }

    [Fact]
    public async Task DirectoryService_RegisterSyncAndSearch_HashesApiKeyAndMergesInMarketplace()
    {
        FederatedStore? stored = null;
        var storedItems = new List<FederatedCatalogItem>();

        var repo = new Mock<IFederatedStoreRepository>();
        repo.Setup(r => r.AddAsync(It.IsAny<FederatedStore>(), It.IsAny<CancellationToken>()))
            .Callback<FederatedStore, CancellationToken>((s, _) => stored = s)
            .Returns(Task.CompletedTask);
        repo.Setup(r => r.GetByInstanceIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => stored is not null && stored.InstanceId == id ? stored : null);
        repo.Setup(r => r.ReplaceCatalogItemsAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<FederatedCatalogItem>>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, IReadOnlyList<FederatedCatalogItem>, CancellationToken>((_, items, _) =>
            {
                storedItems = items.ToList();
                foreach (var item in storedItems)
                {
                    typeof(FederatedCatalogItem).GetProperty(nameof(FederatedCatalogItem.FederatedStore))!
                        .SetValue(item, stored);
                }
            })
            .Returns(Task.CompletedTask);
        repo.Setup(r => r.GetActiveStoresAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => stored is not null ? [stored] : []);
        repo.Setup(r => r.GetActiveStoreBySubdomainAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string sub, DateTime _, CancellationToken _) =>
                stored is not null && string.Equals(stored.Subdomain, sub, StringComparison.OrdinalIgnoreCase) ? stored : null);
        repo.Setup(r => r.SearchActiveCatalogAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string q, DateTime _, CancellationToken _) =>
                storedItems.Where(i => i.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList());

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var tenant = new Mock<ITenantContext>();
        var productRepo = new Mock<IProductRepository>();
        var imageRepo = new Mock<IProductImageRepository>();

        var service = new FederationDirectoryService(
            repo.Object,
            productRepo.Object,
            imageRepo.Object,
            uow.Object,
            tenant.Object,
            Options.Create(new CloudFederationOptions()),
            TimeProvider.System);

        var registration = await service.RegisterAsync(new RegisterFederatedStoreRequest
        {
            StoreName = "Almacén Federación",
            Subdomain = "almacen-fed",
            PublicStorefrontUrl = "https://fed.ejemplo.com/storefront/almacen-fed",
            Address = "San Martín 250",
            Email = "hola@almacen-fed.ejemplo.com",
            Cuit = "30-71234567-1"
        });

        Assert.NotNull(stored);
        Assert.Equal("30712345671", stored!.Cuit);
        Assert.NotEqual(Guid.Empty, registration.InstanceId);
        Assert.False(string.IsNullOrWhiteSpace(registration.ApiKey));
        Assert.NotEqual(registration.ApiKey, stored!.ApiKeyHash);

        var badAuth = await service.SyncCatalogAsync(
            registration.InstanceId,
            "wrong-key",
            new SyncFederatedCatalogRequest { Items = [] });
        Assert.Equal(FederationSyncOutcome.Unauthorized, badAuth.Outcome);

        var okSync = await service.SyncCatalogAsync(
            registration.InstanceId,
            registration.ApiKey,
            new SyncFederatedCatalogRequest
            {
                Items =
                [
                    new FederatedCatalogItemDto
                    {
                        ExternalProductId = Guid.NewGuid(),
                        Name = "Yerba Mate 1kg",
                        Barcode = "7790001000011",
                        UnitType = "Unit",
                        Price = 4500m,
                        Stock = 12m,
                        IsActive = true
                    }
                ]
            });

        Assert.Equal(FederationSyncOutcome.Ok, okSync.Outcome);
        Assert.Equal(1, okSync.Response!.SyncedCount);
        Assert.Equal("products", Assert.Single(okSync.Response.StoredSections!));

        var activeStores = await service.GetActiveFederatedStoresAsync();
        var activeStore = Assert.Single(activeStores);
        Assert.True(activeStore.IsFederated);
        Assert.Equal("https://fed.ejemplo.com/storefront/almacen-fed", activeStore.ExternalStorefrontUrl);
        Assert.Equal("30712345671", activeStore.Cuit);

        var detail = await service.GetActiveFederatedStoreBySubdomainAsync("ALMACEN-FED", new PosSettings());
        Assert.NotNull(detail);
        Assert.True(detail!.IsFederated);
        Assert.Equal("https://fed.ejemplo.com/storefront/almacen-fed", detail.ExternalStorefrontUrl);
        Assert.Equal("30712345671", detail.Cuit);
        Assert.Equal("hola@almacen-fed.ejemplo.com", detail.Email);
        Assert.Equal("San Martín 250", detail.Address);

        var marketplaceRepo = new Mock<IMarketplaceSearchRepository>();
        marketplaceRepo.Setup(r => r.SearchAsync("Yerba", 1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MarketplacePaginatedResult { Items = [], TotalCount = 0 });
        tenant.Setup(t => t.RunAsPlatform(It.IsAny<string>())).Returns(Mock.Of<IDisposable>());

        var marketplaceService = new MarketplaceSearchService(marketplaceRepo.Object, tenant.Object, service);
        var search = await marketplaceService.SearchProductsAsync("Yerba", null, null, 1, 20);

        var hit = Assert.Single(search.Items);
        Assert.Equal("Yerba Mate 1kg", hit.ProductName);
        var storeHit = Assert.Single(hit.Stores);
        Assert.True(storeHit.IsFederated);
        Assert.Equal("https://fed.ejemplo.com/storefront/almacen-fed", storeHit.ExternalStorefrontUrl);
    }

    [Fact]
    public async Task SyncCoordinator_CloudOffline_RecordsErrorWithoutBreakingLocalOperations()
    {
        var storeId = Guid.NewGuid();
        var store = CompleteSellerData(new Store(storeId, "Despensa Local", "Belgrano 10", null, null, null, null, null, null, "despensa-local", DateTime.UtcNow));
        var settings = new StoreSettings(Guid.NewGuid(), storeId);

        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);

        var settingsRepo = new Mock<IStoreSettingsRepository>();
        settingsRepo.Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(settings);

        var client = new Mock<ICloudFederationClient>();
        client.Setup(c => c.RegisterStoreAsync(It.IsAny<string>(), It.IsAny<RegisterFederatedStoreRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Cloud unreachable"));

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.RunAs(storeId, It.IsAny<string>())).Returns(Mock.Of<IDisposable>());

        var policy = new Mock<IDeploymentModePolicy>();
        policy.SetupGet(p => p.Mode).Returns(DeploymentMode.SelfHosted);

        var coordinator = new CloudFederationSyncCoordinator(
            storeRepo.Object,
            settingsRepo.Object,
            Mock.Of<IStorefrontProductRepository>(),
            Mock.Of<IStoreInventoryRepository>(),
            Mock.Of<IStoreProductPriceRepository>(),
            Mock.Of<IStoreCredentialProtector>(),
            client.Object,
            uow.Object,
            tenant.Object,
            policy.Object,
            Options.Create(new CloudFederationOptions
            {
                Endpoint = "https://api.arggonstores.com",
                PublicStorefrontUrl = "https://local.ejemplo.com"
            }),
            TimeProvider.System,
            NullLogger<CloudFederationSyncCoordinator>.Instance);

        var status = await coordinator.RegisterOrSyncStoreAsync(storeId);

        Assert.True(status.IsSelfHosted);
        Assert.False(status.IsRegistered);
        Assert.Contains("Cloud unreachable", status.LastError);
    }

    [Fact]
    public async Task SyncCoordinator_UnregisteredStoreWithoutSellerData_RecordsTheMissingFieldsAndSkipsTheCloud()
    {
        var storeId = Guid.NewGuid();
        var store = new Store(storeId, "Despensa Incompleta", "Belgrano 10", null, null, null, null, null, null, "despensa-incompleta", DateTime.UtcNow);
        var settings = new StoreSettings(Guid.NewGuid(), storeId);

        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);

        var settingsRepo = new Mock<IStoreSettingsRepository>();
        settingsRepo.Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(settings);

        var client = new Mock<ICloudFederationClient>();

        var status = await BuildCoordinator(storeRepo, settingsRepo, client.Object).RegisterOrSyncStoreAsync(storeId);

        Assert.False(status.IsRegistered);
        Assert.Contains("CUIT", status.LastError, StringComparison.Ordinal);
        Assert.Contains("Correo de contacto", status.LastError, StringComparison.Ordinal);
        Assert.Contains("Res. SC 270/2020", status.LastError, StringComparison.Ordinal);
        Assert.Equal(2, status.MissingSellerData.Count);
        client.Verify(c => c.RegisterStoreAsync(
            It.IsAny<string>(), It.IsAny<RegisterFederatedStoreRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        client.Verify(c => c.SyncCatalogAsync(
            It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<SyncFederatedCatalogRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SyncCoordinator_RegisteredStoreWithoutSellerData_KeepsSyncingAndReportsTheGap()
    {
        var storeId = Guid.NewGuid();
        var store = new Store(storeId, "Despensa Legacy", "Belgrano 10", null, null, null, null, null, null, "despensa-legacy", DateTime.UtcNow);
        var settings = new StoreSettings(Guid.NewGuid(), storeId);
        settings.UpdateFederationCredentials(Guid.NewGuid(), "encrypted-key", "https://legacy.ejemplo.com/storefront/despensa-legacy");

        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);

        var settingsRepo = new Mock<IStoreSettingsRepository>();
        settingsRepo.Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(settings);

        var credentials = new Mock<IStoreCredentialProtector>();
        credentials.Setup(p => p.DecryptAsync("encrypted-key", It.IsAny<CancellationToken>())).ReturnsAsync("raw-api-key");

        var storefrontProducts = new Mock<IStorefrontProductRepository>();
        storefrontProducts.Setup(p => p.GetActiveByStoreAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Product>());

        var client = new Mock<ICloudFederationClient>();
        client.Setup(c => c.SyncCatalogAsync(
                It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<SyncFederatedCatalogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SyncFederatedCatalogResponse { SyncedCount = 0, ReceivedAtUtc = DateTime.UtcNow, StoredSections = ["products"] });

        var status = await BuildCoordinator(storeRepo, settingsRepo, client.Object, credentials.Object, storefrontProducts.Object)
            .RegisterOrSyncStoreAsync(storeId);

        Assert.True(status.IsRegistered);
        Assert.Null(status.LastError);
        Assert.Equal(2, status.MissingSellerData.Count);
        client.Verify(c => c.RegisterStoreAsync(
            It.IsAny<string>(), It.IsAny<RegisterFederatedStoreRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        client.Verify(c => c.SyncCatalogAsync(
            It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<SyncFederatedCatalogRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("""{"syncedCount":0,"receivedAtUtc":"2026-12-12T10:00:00Z","storedSections":["products"]}""", null)]
    [InlineData("""{"syncedCount":0,"receivedAtUtc":"2026-12-12T10:00:00Z","storedSections":["other"]}""", "products")]
    [InlineData("""{"syncedCount":0,"receivedAtUtc":"2026-12-12T10:00:00Z","storedSections":[]}""", "products")]
    [InlineData("""{"syncedCount":0,"receivedAtUtc":"2026-12-12T10:00:00Z"}""", "receipt")]
    public async Task SyncCoordinator_RecordsSuccessOnlyWhenTheCloudReceiptNamesEverySectionSent(
        string cloudBody,
        string? expectedError)
    {
        var cloud = new StubCloud(cloudBody);
        var client = new HttpCloudFederationClient(new HttpClient(cloud));

        var status = await SyncRegisteredStoreAsync(client);

        using var sent = JsonDocument.Parse(Assert.Single(cloud.RequestBodies));
        Assert.Equal(1, sent.RootElement.GetProperty("schemaVersion").GetInt32());

        Assert.True(status.IsRegistered);
        if (expectedError is null)
        {
            Assert.Null(status.LastError);
            Assert.Equal(new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc), status.LastSyncedAtUtc);
            return;
        }

        Assert.NotNull(status.LastError);
        Assert.Contains(expectedError, status.LastError, StringComparison.Ordinal);
        Assert.Null(status.LastSyncedAtUtc);
    }

    [Fact]
    public void SyncRequest_WithoutASchemaVersion_ReadsAsVersionOne()
    {
        var request = JsonSerializer.Deserialize<SyncFederatedCatalogRequest>(
            """{"storeName":"Despensa Local","address":"Belgrano 10","items":[]}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.NotNull(request);
        Assert.Equal(1, request.SchemaVersion);
    }

    [Fact]
    public void DirectoryService_RegisterWithoutSellerData_ListsEveryMissingField()
    {
        var service = BuildDirectoryService(out _);

        var ex = Assert.Throws<ArgumentException>(() => service.RegisterAsync(new RegisterFederatedStoreRequest
        {
            StoreName = "Almacén Incompleto",
            Subdomain = "almacen-incompleto",
            PublicStorefrontUrl = "https://incompleto.ejemplo.com/storefront/almacen-incompleto"
        }).GetAwaiter().GetResult());

        Assert.Contains("CUIT", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Domicilio", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Correo de contacto", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Res. SC 270/2020", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DirectoryService_RegisterWithInvalidCuit_IsRefused()
    {
        var service = BuildDirectoryService(out _);

        var ex = Assert.Throws<ArgumentException>(() => service.RegisterAsync(new RegisterFederatedStoreRequest
        {
            StoreName = "Almacén Inválido",
            Subdomain = "almacen-invalido",
            PublicStorefrontUrl = "https://invalido.ejemplo.com/storefront/almacen-invalido",
            Address = "San Martín 250",
            Email = "hola@almacen-invalido.ejemplo.com",
            Cuit = "30-71234567-9"
        }).GetAwaiter().GetResult());

        Assert.Contains("dígito verificador", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DirectoryService_SyncCatalog_PreservesCuitWhenOmittedAndUpdatesWhenProvided()
    {
        FederatedStore? stored = null;
        var service = BuildInMemoryDirectoryService(() => stored, s => stored = s);

        var registration = await service.RegisterAsync(new RegisterFederatedStoreRequest
        {
            StoreName = "Almacén Federación",
            Subdomain = "almacen-fed",
            PublicStorefrontUrl = "https://fed.ejemplo.com/storefront/almacen-fed",
            Address = "San Martín 250",
            Email = "hola@almacen-fed.ejemplo.com",
            Cuit = "30-71234567-1"
        });

        var omitCuitSync = await service.SyncCatalogAsync(
            registration.InstanceId,
            registration.ApiKey,
            new SyncFederatedCatalogRequest { Items = [] });
        Assert.Equal(FederationSyncOutcome.Ok, omitCuitSync.Outcome);
        Assert.Equal("30712345671", stored!.Cuit);

        var invalidCuitSync = await service.SyncCatalogAsync(
            registration.InstanceId,
            registration.ApiKey,
            new SyncFederatedCatalogRequest { Cuit = "30-71234567-9", Items = [] });
        Assert.Equal(FederationSyncOutcome.InvalidCuit, invalidCuitSync.Outcome);
        Assert.Equal("30712345671", stored.Cuit);

        var updatedCuitSync = await service.SyncCatalogAsync(
            registration.InstanceId,
            registration.ApiKey,
            new SyncFederatedCatalogRequest { Cuit = "20-12345678-6", Items = [] });
        Assert.Equal(FederationSyncOutcome.Ok, updatedCuitSync.Outcome);
        Assert.Equal("20123456786", stored.Cuit);

        var summary = Assert.Single(await service.GetActiveFederatedStoresAsync());
        Assert.Equal("20123456786", summary.Cuit);

        var detail = await service.GetActiveFederatedStoreBySubdomainAsync("almacen-fed", new PosSettings());
        Assert.NotNull(detail);
        Assert.Equal("20123456786", detail!.Cuit);
    }

    [Fact]
    public async Task DirectoryService_LegacyStoreWithoutCuit_WorksAndBackfillsCuitOnSync()
    {
        var rawApiKey = "legacy-api-key";
        var instanceId = Guid.NewGuid();
        var stored = new FederatedStore(
            id: Guid.NewGuid(),
            instanceId: instanceId,
            storeName: "Despensa Legacy",
            subdomain: "despensa-legacy",
            publicStorefrontUrl: "https://legacy.ejemplo.com/storefront/despensa-legacy",
            address: "Belgrano 10",
            apiKeyHash: FederationDirectoryService.ComputeSha256Hex(rawApiKey),
            nowUtc: DateTime.UtcNow,
            email: "hola@legacy.ejemplo.com",
            cuit: null);

        var service = BuildInMemoryDirectoryService(() => stored, s => stored = s);

        var summaryBefore = Assert.Single(await service.GetActiveFederatedStoresAsync());
        Assert.Null(summaryBefore.Cuit);
        Assert.Equal("Despensa Legacy", summaryBefore.Name);

        var detailBefore = await service.GetActiveFederatedStoreBySubdomainAsync("despensa-legacy", new PosSettings());
        Assert.NotNull(detailBefore);
        Assert.Null(detailBefore!.Cuit);
        Assert.Equal("Belgrano 10", detailBefore.Address);
        Assert.Equal("hola@legacy.ejemplo.com", detailBefore.Email);

        var sync = await service.SyncCatalogAsync(
            instanceId,
            rawApiKey,
            new SyncFederatedCatalogRequest { Cuit = "30-71234567-1", Items = [] });
        Assert.Equal(FederationSyncOutcome.Ok, sync.Outcome);
        Assert.Equal("30712345671", stored.Cuit);

        var detailAfter = await service.GetActiveFederatedStoreBySubdomainAsync("despensa-legacy", new PosSettings());
        Assert.NotNull(detailAfter);
        Assert.Equal("30712345671", detailAfter!.Cuit);
    }

    [Fact]
    public async Task SyncCoordinator_IncludesCuitInCatalogSyncRequest()
    {
        var cloud = new StubCloud("""{"syncedCount":0,"receivedAtUtc":"2026-12-12T10:00:00Z","storedSections":["products"]}""");
        var client = new HttpCloudFederationClient(new HttpClient(cloud));

        var status = await SyncRegisteredStoreAsync(client);

        Assert.Null(status.LastError);
        using var sent = JsonDocument.Parse(Assert.Single(cloud.RequestBodies));
        Assert.Equal("20123456786", sent.RootElement.GetProperty("cuit").GetString());
    }

    private static async Task<FederationStatusDto> SyncRegisteredStoreAsync(ICloudFederationClient client)
    {
        var storeId = Guid.NewGuid();
        var store = CompleteSellerData(new Store(storeId, "Despensa Federada", "Belgrano 10", null, null, null, null, null, null, "despensa-federada", DateTime.UtcNow));
        var settings = new StoreSettings(Guid.NewGuid(), storeId);
        settings.UpdateFederationCredentials(Guid.NewGuid(), "encrypted-key", "https://federada.ejemplo.com/storefront/despensa-federada");

        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);

        var settingsRepo = new Mock<IStoreSettingsRepository>();
        settingsRepo.Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(settings);

        var credentials = new Mock<IStoreCredentialProtector>();
        credentials.Setup(p => p.DecryptAsync("encrypted-key", It.IsAny<CancellationToken>())).ReturnsAsync("raw-api-key");

        var storefrontProducts = new Mock<IStorefrontProductRepository>();
        storefrontProducts.Setup(p => p.GetActiveByStoreAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Product>());

        return await BuildCoordinator(storeRepo, settingsRepo, client, credentials.Object, storefrontProducts.Object)
            .RegisterOrSyncStoreAsync(storeId);
    }

    private static CloudFederationSyncCoordinator BuildCoordinator(
        Mock<IStoreRepository> storeRepo,
        Mock<IStoreSettingsRepository> settingsRepo,
        ICloudFederationClient client,
        IStoreCredentialProtector? credentialProtector = null,
        IStorefrontProductRepository? storefrontProductRepository = null)
    {
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.RunAs(It.IsAny<Guid>(), It.IsAny<string>())).Returns(Mock.Of<IDisposable>());

        var policy = new Mock<IDeploymentModePolicy>();
        policy.SetupGet(p => p.Mode).Returns(DeploymentMode.SelfHosted);

        return new CloudFederationSyncCoordinator(
            storeRepo.Object,
            settingsRepo.Object,
            storefrontProductRepository ?? Mock.Of<IStorefrontProductRepository>(),
            Mock.Of<IStoreInventoryRepository>(),
            Mock.Of<IStoreProductPriceRepository>(),
            credentialProtector ?? Mock.Of<IStoreCredentialProtector>(),
            client,
            uow.Object,
            tenant.Object,
            policy.Object,
            Options.Create(new CloudFederationOptions
            {
                Endpoint = "https://api.arggonstores.com",
                PublicStorefrontUrl = "https://local.ejemplo.com"
            }),
            TimeProvider.System,
            NullLogger<CloudFederationSyncCoordinator>.Instance);
    }

    private static FederationDirectoryService BuildInMemoryDirectoryService(
        Func<FederatedStore?> getStored,
        Action<FederatedStore> setStored)
    {
        var repo = new Mock<IFederatedStoreRepository>();
        repo.Setup(r => r.AddAsync(It.IsAny<FederatedStore>(), It.IsAny<CancellationToken>()))
            .Callback<FederatedStore, CancellationToken>((s, _) => setStored(s))
            .Returns(Task.CompletedTask);
        repo.Setup(r => r.GetByInstanceIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) =>
            {
                var current = getStored();
                return current is not null && current.InstanceId == id ? current : null;
            });
        repo.Setup(r => r.GetActiveStoresAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => getStored() is { } current ? [current] : []);
        repo.Setup(r => r.GetActiveStoreBySubdomainAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string sub, DateTime _, CancellationToken _) =>
            {
                var current = getStored();
                return current is not null && string.Equals(current.Subdomain, sub, StringComparison.OrdinalIgnoreCase)
                    ? current
                    : null;
            });
        repo.Setup(r => r.ReplaceCatalogItemsAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<FederatedCatalogItem>>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        return new FederationDirectoryService(
            repo.Object,
            Mock.Of<IProductRepository>(),
            Mock.Of<IProductImageRepository>(),
            uow.Object,
            new Mock<ITenantContext>().Object,
            Options.Create(new CloudFederationOptions()),
            TimeProvider.System);
    }

    private static FederationDirectoryService BuildDirectoryService(out Mock<IFederatedStoreRepository> repo)
    {
        repo = new Mock<IFederatedStoreRepository>();
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        return new FederationDirectoryService(
            repo.Object,
            Mock.Of<IProductRepository>(),
            Mock.Of<IProductImageRepository>(),
            uow.Object,
            new Mock<ITenantContext>().Object,
            Options.Create(new CloudFederationOptions()),
            TimeProvider.System);
    }

    private static Store CompleteSellerData(Store store)
    {
        store.Update(null, null, null, "ventas@despensa.test", null, null, null, null, null);
        store.UpdateFiscalData("20-12345678-6", "Despensa Local S.R.L.", null, null, null);
        return store;
    }

    private sealed class StubCloud : HttpMessageHandler
    {
        private readonly string _body;

        public List<string> RequestBodies { get; } = [];

        public StubCloud(string body)
        {
            _body = body;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestBodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json")
            };
        }
    }
}
