using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

public class FederatedStore
{
    public FederatedStore()
    {
    }

    public FederatedStore(
        Guid id,
        Guid instanceId,
        string storeName,
        string subdomain,
        string publicStorefrontUrl,
        string address,
        string apiKeyHash,
        DateTime nowUtc,
        string? phone = null,
        string? email = null,
        string? hours = null,
        string? logoUrl = null,
        double? latitude = null,
        double? longitude = null)
    {
        Id = id;
        InstanceId = instanceId;
        StoreName = storeName;
        Subdomain = subdomain;
        PublicStorefrontUrl = publicStorefrontUrl;
        Address = address;
        ApiKeyHash = apiKeyHash;
        Phone = phone;
        Email = email;
        Hours = hours;
        LogoUrl = logoUrl;
        Latitude = latitude;
        Longitude = longitude;
        Status = FederatedStoreStatus.Active;
        RegisteredAtUtc = nowUtc;
        LastHeartbeatUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid InstanceId { get; private set; }
    public string StoreName { get; private set; } = string.Empty;
    public string Subdomain { get; private set; } = string.Empty;
    public string PublicStorefrontUrl { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? Hours { get; private set; }
    public string? LogoUrl { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public string ApiKeyHash { get; private set; } = string.Empty;
    public FederatedStoreStatus Status { get; private set; }
    public DateTime RegisteredAtUtc { get; private set; }
    public DateTime LastHeartbeatUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public ICollection<FederatedCatalogItem> CatalogItems { get; private set; } = [];

    public void UpdateProfileAndHeartbeat(
        string? storeName,
        string? address,
        string? publicStorefrontUrl,
        double? latitude,
        double? longitude,
        DateTime nowUtc)
    {
        if (!string.IsNullOrWhiteSpace(storeName))
            StoreName = storeName.Trim();
        if (address is not null)
            Address = address.Trim();
        if (!string.IsNullOrWhiteSpace(publicStorefrontUrl))
            PublicStorefrontUrl = publicStorefrontUrl.Trim();
        if (latitude.HasValue)
            Latitude = latitude;
        if (longitude.HasValue)
            Longitude = longitude;

        if (Status == FederatedStoreStatus.Stale)
            Status = FederatedStoreStatus.Active;

        LastHeartbeatUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public void Revoke(DateTime nowUtc)
    {
        Status = FederatedStoreStatus.Revoked;
        UpdatedAtUtc = nowUtc;
    }
}
