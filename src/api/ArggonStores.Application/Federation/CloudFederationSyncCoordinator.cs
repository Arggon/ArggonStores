using ArggonStores.Application.Common;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Shared.Federation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Federation;

public sealed class CloudFederationSyncCoordinator : ICloudFederationSyncCoordinator
{
    private readonly IStoreRepository _storeRepository;
    private readonly IStoreSettingsRepository _storeSettingsRepository;
    private readonly IStorefrontProductRepository _storefrontProductRepository;
    private readonly IStoreInventoryRepository _inventoryRepository;
    private readonly IStoreProductPriceRepository _priceRepository;
    private readonly IStoreCredentialProtector _credentialProtector;
    private readonly ICloudFederationClient _federationClient;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITenantContext _tenantContext;
    private readonly IDeploymentModePolicy _deploymentModePolicy;
    private readonly CloudFederationOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CloudFederationSyncCoordinator> _logger;

    public CloudFederationSyncCoordinator(
        IStoreRepository storeRepository,
        IStoreSettingsRepository storeSettingsRepository,
        IStorefrontProductRepository storefrontProductRepository,
        IStoreInventoryRepository inventoryRepository,
        IStoreProductPriceRepository priceRepository,
        IStoreCredentialProtector credentialProtector,
        ICloudFederationClient federationClient,
        IUnitOfWork unitOfWork,
        ITenantContext tenantContext,
        IDeploymentModePolicy deploymentModePolicy,
        IOptions<CloudFederationOptions> options,
        TimeProvider timeProvider,
        ILogger<CloudFederationSyncCoordinator> logger)
    {
        _storeRepository = storeRepository;
        _storeSettingsRepository = storeSettingsRepository;
        _storefrontProductRepository = storefrontProductRepository;
        _inventoryRepository = inventoryRepository;
        _priceRepository = priceRepository;
        _credentialProtector = credentialProtector;
        _federationClient = federationClient;
        _unitOfWork = unitOfWork;
        _tenantContext = tenantContext;
        _deploymentModePolicy = deploymentModePolicy;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<FederationStatusDto> GetStatusAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        Store? store;
        StoreSettings? settings;
        using (_tenantContext.RunAs(storeId, "federation-status"))
        {
            store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
            settings = await _storeSettingsRepository.GetByStoreIdAsync(storeId, cancellationToken);
        }

        var resolvedUrl = ResolvePublicStorefrontUrl(store, settings, null);
        return BuildStatusDto(settings, resolvedUrl, store.MissingSellerIdentityFields());
    }

    public async Task<FederationStatusDto> RegisterOrSyncStoreAsync(
        Guid storeId,
        string? publicStorefrontUrlOverride = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsFederationActive())
            return await GetStatusAsync(storeId, cancellationToken);

        using (_tenantContext.RunAs(storeId, "federation-sync"))
        {
            var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
            if (store is null)
                throw new KeyNotFoundException($"Store {storeId} was not found.");

            var settings = await _storeSettingsRepository.GetByStoreIdAsync(storeId, cancellationToken);
            if (settings is null)
            {
                settings = new StoreSettings(Guid.NewGuid(), storeId);
                await _storeSettingsRepository.AddAsync(settings, cancellationToken);
            }

            if (!string.IsNullOrWhiteSpace(publicStorefrontUrlOverride))
            {
                settings.UpdateFederationPublicStorefrontUrl(publicStorefrontUrlOverride);
            }

            var storefrontUrl = ResolvePublicStorefrontUrl(store, settings, publicStorefrontUrlOverride);
            var missingSellerData = store.MissingSellerIdentityFields();

            if (settings.FederationInstanceId is null
                && missingSellerData.Count > 0)
            {
                settings.RecordFederationSyncFailure(
                    $"La Res. SC 270/2020 exige mostrar los datos del vendedor antes de la compra. Completá: {string.Join(", ", missingSellerData)}.");
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                return BuildStatusDto(settings, storefrontUrl, missingSellerData);
            }

            if (string.IsNullOrWhiteSpace(storefrontUrl))
            {
                settings.RecordFederationSyncFailure("PublicStorefrontUrl is not configured.");
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                return BuildStatusDto(settings, storefrontUrl, missingSellerData);
            }

            if (string.IsNullOrWhiteSpace(_options.Endpoint))
            {
                settings.RecordFederationSyncFailure("CloudFederation:Endpoint is not configured.");
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                return BuildStatusDto(settings, storefrontUrl, missingSellerData);
            }

            try
            {
                Guid instanceId;
                string apiKey;

                if (settings.FederationInstanceId is null || string.IsNullOrWhiteSpace(settings.FederationApiKeyEncrypted))
                {
                    var registerResponse = await _federationClient.RegisterStoreAsync(
                        _options.Endpoint,
                        new RegisterFederatedStoreRequest
                        {
                            StoreName = store.Name,
                            Subdomain = store.Subdomain,
                            PublicStorefrontUrl = storefrontUrl,
                            Address = store.Address,
                            Phone = store.Phone,
                            Email = store.Email,
                            Cuit = store.Cuit ?? string.Empty,
                            Hours = store.Hours,
                            LogoUrl = store.LogoUrl,
                            Latitude = store.Latitude,
                            Longitude = store.Longitude
                        },
                        cancellationToken);

                    instanceId = registerResponse.InstanceId;
                    apiKey = registerResponse.ApiKey;
                    var encryptedKey = await _credentialProtector.EncryptAsync(apiKey, cancellationToken);
                    settings.UpdateFederationCredentials(instanceId, encryptedKey, storefrontUrl);
                }
                else
                {
                    instanceId = settings.FederationInstanceId.Value;
                    apiKey = await _credentialProtector.DecryptAsync(settings.FederationApiKeyEncrypted, cancellationToken);
                }

                var items = await BuildCatalogItemsAsync(storeId, cancellationToken);
                var syncResponse = await _federationClient.SyncCatalogAsync(
                    _options.Endpoint,
                    instanceId,
                    apiKey,
                    new SyncFederatedCatalogRequest
                    {
                        SchemaVersion = FederatedCatalogSync.SchemaVersion,
                        StoreName = store.Name,
                        Address = store.Address,
                        PublicStorefrontUrl = storefrontUrl,
                        Latitude = store.Latitude,
                        Longitude = store.Longitude,
                        Cuit = store.Cuit,
                        Items = items
                    },
                    cancellationToken);

                var unconfirmed = DescribeUnconfirmedSections(syncResponse.StoredSections);
                if (unconfirmed is not null)
                {
                    _logger.LogWarning("Cloud federation sync for store {StoreId} is not confirmed: {Reason}", storeId, unconfirmed);
                    settings.RecordFederationSyncFailure(unconfirmed);
                    await _unitOfWork.SaveChangesAsync(cancellationToken);
                    return BuildStatusDto(settings, storefrontUrl, missingSellerData);
                }

                settings.RecordFederationSyncSuccess(syncResponse.ReceivedAtUtc == default
                    ? _timeProvider.GetUtcNow().UtcDateTime
                    : syncResponse.ReceivedAtUtc);

                await _unitOfWork.SaveChangesAsync(cancellationToken);
                return BuildStatusDto(settings, storefrontUrl, missingSellerData);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Cloud federation sync failed for store {StoreId}", storeId);
                settings.RecordFederationSyncFailure(ex.Message);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                return BuildStatusDto(settings, storefrontUrl, missingSellerData);
            }
        }
    }

    public async Task<int> SyncAllActiveStoresAsync(CancellationToken cancellationToken = default)
    {
        if (!IsFederationActive())
            return 0;

        List<Store> stores;
        using (_tenantContext.RunAsPlatform("federation-sync-list"))
        {
            var all = await _storeRepository.GetAllAsync(cancellationToken);
            stores = all.Where(s => s.IsActive).ToList();
        }

        var synced = 0;
        foreach (var store in stores)
        {
            var status = await RegisterOrSyncStoreAsync(store.Id, null, cancellationToken);
            if (status.IsRegistered && string.IsNullOrEmpty(status.LastError))
                synced++;
        }

        return synced;
    }

    private static string? DescribeUnconfirmedSections(IReadOnlyList<string>? storedSections)
    {
        if (storedSections is null)
            return "The cloud returned no catalog receipt, so the sync is not confirmed.";

        string[] sentSections = [FederatedCatalogSync.ProductsSection];
        var missing = sentSections.Where(section => !storedSections.Contains(section, StringComparer.Ordinal)).ToList();

        return missing.Count == 0
            ? null
            : $"The cloud did not confirm these catalog sections: {string.Join(", ", missing)}.";
    }

    private async Task<List<FederatedCatalogItemDto>> BuildCatalogItemsAsync(Guid storeId, CancellationToken cancellationToken)
    {
        var products = await _storefrontProductRepository.GetActiveByStoreAsync(storeId, cancellationToken);
        if (products.Count == 0)
            return [];

        var productIds = products.Select(p => p.Id).ToList();
        var inventories = await _inventoryRepository.GetStockForProductIdsAsync(storeId, productIds, cancellationToken);
        var prices = await _priceRepository.GetPricesForProductsAsync(storeId, productIds, cancellationToken);

        var stockByProduct = inventories.ToDictionary(i => i.ProductId, i => i.Stock);
        var priceByProduct = prices.ToDictionary(p => p.ProductId, p => p.Price);

        var items = new List<FederatedCatalogItemDto>(products.Count);
        foreach (var product in products)
        {
            var stock = stockByProduct.TryGetValue(product.Id, out var s) ? s : 0m;
            var price = priceByProduct.TryGetValue(product.Id, out var p) ? p : 0m;
            if (stock <= 0 || price <= 0)
                continue;

            items.Add(new FederatedCatalogItemDto
            {
                ExternalProductId = product.Id,
                Name = product.Name,
                Barcode = product.Barcode,
                UnitType = product.UnitType.ToString(),
                Price = price,
                Stock = stock,
                IsActive = product.IsActive
            });
        }

        return items;
    }

    private bool IsFederationActive()
    {
        if (_options.Enabled.HasValue)
            return _options.Enabled.Value;

        return _deploymentModePolicy.Mode == DeploymentMode.SelfHosted;
    }

    private string? ResolvePublicStorefrontUrl(Store? store, StoreSettings? settings, string? overrideUrl)
    {
        if (!string.IsNullOrWhiteSpace(overrideUrl))
            return overrideUrl.Trim().TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(settings?.FederationPublicStorefrontUrl))
            return settings.FederationPublicStorefrontUrl.Trim().TrimEnd('/');

        if (string.IsNullOrWhiteSpace(_options.PublicStorefrontUrl))
            return null;

        var baseUrl = _options.PublicStorefrontUrl.Trim().TrimEnd('/');
        if (store is null || baseUrl.Contains("/storefront/", StringComparison.OrdinalIgnoreCase))
            return baseUrl;

        return $"{baseUrl}/storefront/{store.Subdomain}";
    }

    private FederationStatusDto BuildStatusDto(StoreSettings? settings, string? resolvedUrl, IReadOnlyList<string> missingSellerData)
    {
        return new FederationStatusDto
        {
            IsSelfHosted = _deploymentModePolicy.Mode == DeploymentMode.SelfHosted,
            Enabled = IsFederationActive(),
            CloudEndpoint = _options.Endpoint,
            PublicStorefrontUrl = resolvedUrl,
            InstanceId = settings?.FederationInstanceId,
            IsRegistered = settings?.FederationInstanceId is not null && !string.IsNullOrWhiteSpace(settings.FederationApiKeyEncrypted),
            LastSyncedAtUtc = settings?.FederationLastSyncedAtUtc,
            LastError = settings?.FederationLastError,
            MissingSellerData = missingSellerData
        };
    }
}
