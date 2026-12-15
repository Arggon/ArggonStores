using System.Security.Cryptography;
using System.Text;
using ArggonStores.Application.Common;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Shared.Federation;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Federation;

public sealed class FederationDirectoryService : IFederationDirectoryService
{
    private readonly IFederatedStoreRepository _federatedStoreRepository;
    private readonly IProductRepository _productRepository;
    private readonly IProductImageRepository _productImageRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITenantContext _tenantContext;
    private readonly CloudFederationOptions _options;
    private readonly TimeProvider _timeProvider;

    public FederationDirectoryService(
        IFederatedStoreRepository federatedStoreRepository,
        IProductRepository productRepository,
        IProductImageRepository productImageRepository,
        IUnitOfWork unitOfWork,
        ITenantContext tenantContext,
        IOptions<CloudFederationOptions> options,
        TimeProvider timeProvider)
    {
        _federatedStoreRepository = federatedStoreRepository;
        _productRepository = productRepository;
        _productImageRepository = productImageRepository;
        _unitOfWork = unitOfWork;
        _tenantContext = tenantContext;
        _options = options.Value;
        _timeProvider = timeProvider;
    }

    public async Task<RegisterFederatedStoreResponse> RegisterAsync(
        RegisterFederatedStoreRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.StoreName))
            throw new ArgumentException("StoreName is required.", nameof(request));

        if (string.IsNullOrWhiteSpace(request.Subdomain))
            throw new ArgumentException("Subdomain is required.", nameof(request));

        var missingSellerData = new List<string>();
        if (string.IsNullOrWhiteSpace(request.Cuit))
            missingSellerData.Add("CUIT");
        if (string.IsNullOrWhiteSpace(request.Address))
            missingSellerData.Add("Domicilio");
        if (string.IsNullOrWhiteSpace(request.Email))
            missingSellerData.Add("Correo de contacto");
        if (missingSellerData.Count > 0)
            throw new ArgumentException(
                $"La Res. SC 270/2020 exige mostrar los datos del vendedor antes de la compra. Faltan: {string.Join(", ", missingSellerData)}.",
                nameof(request));

        if (!Domain.ValueObjects.Cuit.IsValid(request.Cuit))
            throw new ArgumentException("El CUIT debe tener 11 dígitos y un dígito verificador válido.", nameof(request));

        if (!FederatedUrlValidator.TryValidateStorefrontUrl(
                request.PublicStorefrontUrl,
                _options.AllowPrivateNetworkUrls,
                out var normalizedUrl,
                out var urlError))
        {
            throw new ArgumentException(urlError, nameof(request));
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var instanceId = Guid.NewGuid();
        var rawApiKey = GenerateApiKey();
        var apiKeyHash = ComputeSha256Hex(rawApiKey);

        var federatedStore = new FederatedStore(
            id: Guid.NewGuid(),
            instanceId: instanceId,
            storeName: request.StoreName.Trim(),
            subdomain: request.Subdomain.Trim().ToLowerInvariant(),
            publicStorefrontUrl: normalizedUrl,
            address: (request.Address ?? string.Empty).Trim(),
            apiKeyHash: apiKeyHash,
            nowUtc: nowUtc,
            phone: request.Phone?.Trim(),
            email: request.Email?.Trim(),
            hours: request.Hours?.Trim(),
            logoUrl: request.LogoUrl?.Trim(),
            latitude: request.Latitude,
            longitude: request.Longitude,
            cuit: Domain.ValueObjects.Cuit.Normalize(request.Cuit));

        await _federatedStoreRepository.AddAsync(federatedStore, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new RegisterFederatedStoreResponse
        {
            InstanceId = instanceId,
            ApiKey = rawApiKey,
            RegisteredAtUtc = nowUtc
        };
    }

    public async Task<FederationSyncResult> SyncCatalogAsync(
        Guid instanceId,
        string apiKey,
        SyncFederatedCatalogRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return new FederationSyncResult(FederationSyncOutcome.Unauthorized, Error: "Missing federation key.");

        var store = await _federatedStoreRepository.GetByInstanceIdAsync(instanceId, cancellationToken);
        if (store is null)
            return new FederationSyncResult(FederationSyncOutcome.NotFound, Error: "Federated instance not found.");

        if (store.Status == FederatedStoreStatus.Revoked || !VerifyApiKey(apiKey, store.ApiKeyHash))
            return new FederationSyncResult(FederationSyncOutcome.Unauthorized, Error: "Invalid federation key.");

        string? validatedUrl = null;
        if (!string.IsNullOrWhiteSpace(request.PublicStorefrontUrl))
        {
            if (!FederatedUrlValidator.TryValidateStorefrontUrl(
                    request.PublicStorefrontUrl,
                    _options.AllowPrivateNetworkUrls,
                    out var normalizedUrl,
                    out var urlError))
            {
                return new FederationSyncResult(FederationSyncOutcome.InvalidUrl, Error: urlError);
            }

            validatedUrl = normalizedUrl;
        }

        string? normalizedCuit = null;
        if (!string.IsNullOrWhiteSpace(request.Cuit))
        {
            if (!Domain.ValueObjects.Cuit.IsValid(request.Cuit))
                return new FederationSyncResult(
                    FederationSyncOutcome.InvalidCuit,
                    Error: "El CUIT debe tener 11 dígitos y un dígito verificador válido.");

            normalizedCuit = Domain.ValueObjects.Cuit.Normalize(request.Cuit);
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        store.UpdateProfileAndHeartbeat(
            request.StoreName,
            request.Address,
            validatedUrl,
            request.Latitude,
            request.Longitude,
            nowUtc,
            normalizedCuit);

        var items = (request.Items ?? [])
            .Where(i => i.ExternalProductId != Guid.Empty && !string.IsNullOrWhiteSpace(i.Name))
            .GroupBy(i => i.ExternalProductId)
            .Select(g => g.First())
            .Take(5000)
            .Select(i => new FederatedCatalogItem(
                id: Guid.NewGuid(),
                federatedStoreId: store.Id,
                externalProductId: i.ExternalProductId,
                name: i.Name.Trim().Length > 200 ? i.Name.Trim()[..200] : i.Name.Trim(),
                barcode: string.IsNullOrWhiteSpace(i.Barcode) ? null : i.Barcode.Trim(),
                unitType: string.IsNullOrWhiteSpace(i.UnitType) ? "Unit" : i.UnitType.Trim(),
                price: i.Price < 0 ? 0 : i.Price,
                stock: i.Stock < 0 ? 0 : i.Stock,
                isActive: i.IsActive,
                nowUtc: nowUtc))
            .ToList();

        await _federatedStoreRepository.ReplaceCatalogItemsAsync(store.Id, items, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new FederationSyncResult(
            FederationSyncOutcome.Ok,
            new SyncFederatedCatalogResponse
            {
                SyncedCount = items.Count,
                ReceivedAtUtc = nowUtc,
                StoredSections = [FederatedCatalogSync.ProductsSection]
            });
    }

    public async Task<PaginatedResponse<MasterCatalogItemDto>> GetMasterCatalogAsync(
        int page = 1,
        int pageSize = 100,
        CancellationToken cancellationToken = default)
    {
        var (normalizedPage, normalizedPageSize) = Pagination.Normalize(page, Math.Min(pageSize, 200));

        List<Product> products;
        int totalCount;
        List<ProductImageReference> images;
        using (_tenantContext.RunAsPlatform("federation-master-catalog"))
        {
            (products, totalCount) = await _productRepository.GetCatalogPaginatedAsync(
                normalizedPage,
                normalizedPageSize,
                cancellationToken);

            var ids = products.Select(p => p.Id).ToList();
            images = ids.Count > 0
                ? await _productImageRepository.GetReferencesByProductIdsAsync(ids, cancellationToken)
                : [];
        }

        var imagesByProduct = images
            .GroupBy(i => i.ProductId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(x => x.SortOrder).Select(x => $"/api/product-images/{x.Id}").ToList());

        var items = products
            .Select(p => new MasterCatalogItemDto
            {
                ProductId = p.Id,
                Name = p.Name,
                Barcode = p.Barcode,
                UnitType = p.UnitType.ToString(),
                ImageUrls = imagesByProduct.TryGetValue(p.Id, out var urls) ? urls : []
            })
            .ToList();

        return new PaginatedResponse<MasterCatalogItemDto>
        {
            Items = items,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            TotalCount = totalCount
        };
    }

    public async Task<List<StoreSummaryDto>> GetActiveFederatedStoresAsync(
        CancellationToken cancellationToken = default)
    {
        var minHeartbeatUtc = GetMinActiveHeartbeatUtc();
        var stores = await _federatedStoreRepository.GetActiveStoresAsync(minHeartbeatUtc, cancellationToken);

        return stores
            .Select(s => new StoreSummaryDto
            {
                Id = s.Id,
                Name = s.StoreName,
                LogoUrl = s.LogoUrl,
                Address = s.Address,
                Subdomain = s.Subdomain,
                Cuit = string.IsNullOrWhiteSpace(s.Cuit) ? null : s.Cuit.Trim(),
                IsActive = true,
                IsFederated = true,
                ExternalStorefrontUrl = s.PublicStorefrontUrl
            })
            .ToList();
    }

    public async Task<PublicStoreDto?> GetActiveFederatedStoreBySubdomainAsync(
        string subdomain,
        PosSettings posSettings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(posSettings);
        if (string.IsNullOrWhiteSpace(subdomain))
            return null;

        var normalized = subdomain.Trim().ToLowerInvariant();
        var minHeartbeatUtc = GetMinActiveHeartbeatUtc();
        var store = await _federatedStoreRepository.GetActiveStoreBySubdomainAsync(
            normalized,
            minHeartbeatUtc,
            cancellationToken);

        return store is null
            ? null
            : PublicStoreMapper.ToPublicStoreDto(store, posSettings);
    }

    public async Task<List<SearchResult>> SearchFederatedProductsAsync(
        string query,
        double? lat,
        double? lng,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        var minHeartbeatUtc = GetMinActiveHeartbeatUtc();
        var hits = await _federatedStoreRepository.SearchActiveCatalogAsync(query, minHeartbeatUtc, cancellationToken);
        if (hits.Count == 0)
            return [];

        var grouped = hits.GroupBy(h =>
            !string.IsNullOrWhiteSpace(h.Barcode)
                ? $"ean:{h.Barcode.Trim().ToLowerInvariant()}"
                : $"name:{h.Name.Trim().ToLowerInvariant()}");

        var results = new List<SearchResult>();
        foreach (var group in grouped)
        {
            var first = group.First();
            var stores = group.Select(h => new StoreProductResult
            {
                StoreId = h.FederatedStoreId,
                StoreName = h.FederatedStore.StoreName,
                Subdomain = h.FederatedStore.Subdomain,
                Stock = h.Stock,
                Price = h.Price,
                IsFederated = true,
                ExternalStorefrontUrl = h.FederatedStore.PublicStorefrontUrl,
                Distance = lat.HasValue && lng.HasValue && h.FederatedStore.Latitude.HasValue && h.FederatedStore.Longitude.HasValue
                    ? CalculateDistance(lat.Value, lng.Value, h.FederatedStore.Latitude.Value, h.FederatedStore.Longitude.Value)
                    : null
            }).ToList();

            if (lat.HasValue && lng.HasValue)
                stores = stores.OrderBy(s => s.Distance).ToList();

            results.Add(new SearchResult
            {
                ProductId = first.ExternalProductId,
                ProductName = first.Name,
                Barcode = first.Barcode,
                Price = stores.Min(s => s.Price),
                UnitType = first.UnitType,
                Stores = stores
            });
        }

        return results;
    }

    private DateTime GetMinActiveHeartbeatUtc()
    {
        var windowHours = Math.Max(1, _options.ActiveHeartbeatWindowHours);
        return _timeProvider.GetUtcNow().UtcDateTime.AddHours(-windowHours);
    }

    private static string GenerateApiKey()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    internal static string ComputeSha256Hex(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static bool VerifyApiKey(string rawKey, string expectedHexHash)
    {
        var actualHex = ComputeSha256Hex(rawKey);
        var actualBytes = Encoding.ASCII.GetBytes(actualHex);
        var expectedBytes = Encoding.ASCII.GetBytes(expectedHexHash.ToLowerInvariant());
        return actualBytes.Length == expectedBytes.Length
            && CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    private static double CalculateDistance(double lat1, double lng1, double lat2, double lng2)
    {
        const double R = 6371;
        var dLat = (lat2 - lat1) * Math.PI / 180;
        var dLng = (lng2 - lng1) * Math.PI / 180;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) *
                Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return R * c;
    }
}
