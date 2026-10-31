using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

public class StoreSettings : ITenantScoped
{
    public StoreSettings()
    {
    }

    public StoreSettings(Guid id, Guid storeId)
    {
        Id = id;
        StoreId = storeId;
        RequireIndependentApprover = true;
        CreatedAt = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public bool RequireIndependentApprover { get; private set; } = true;
    // Commerce capability toggle (spec store-commerce-capabilities-140): delivery
    // works for every store by default — the switch only turns it off, so existing
    // and new rows keep today's behavior (column default true).
    public bool DeliveryEnabled { get; private set; } = true;
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public string? Timezone { get; private set; }

    public bool? MercadoPagoEnabled { get; private set; }
    public string? MercadoPagoAccessTokenEncrypted { get; private set; }
    public string? MercadoPagoPublicKey { get; private set; }
    public string? MercadoPagoWebhookSecretEncrypted { get; private set; }
    public string? MercadoPagoMode { get; private set; }
    public string? MercadoPagoCollectorId { get; private set; }
    public string? MercadoPagoUserId { get; private set; }
    public string? MercadoPagoRefreshTokenEncrypted { get; private set; }
    public string? MercadoPagoSellerEmail { get; private set; }
    public DateTime? MercadoPagoUpdatedAt { get; private set; }
    public DateTime? MercadoPagoAuthorizedAt { get; private set; }

    /// <summary>
    /// #1054: partial unique index on linked MP user id. Postgres reports this name as
    /// <c>ConstraintName</c> on 23505 so OAuth link persistence can map the race loser to
    /// <c>Error.Conflict</c> (same copy as the #1049 app-level refusal).
    /// </summary>
    public const string MercadoPagoUserIdUniqueIndexName = "UX_StoreSettings_MercadoPagoUserId";


    public void UpdateRequireIndependentApprover(bool value)
    {
        RequireIndependentApprover = value;
        UpdatedAt = DateTime.UtcNow;
    }

    public void UpdateDeliveryEnabled(bool value)
    {
        DeliveryEnabled = value;
        UpdatedAt = DateTime.UtcNow;
    }

    public void UpdateTimezone(string? value)
    {
        Timezone = value;
        UpdatedAt = DateTime.UtcNow;
    }

    public void UpdateMercadoPagoCredentials(
        bool? enabled,
        string? accessTokenEncrypted,
        string? publicKey,
        string? webhookSecretEncrypted,
        string? mode,
        string? collectorId,
        string? userId,
        string? refreshTokenEncrypted,
        DateTime? authorizedAt = null,
        string? sellerEmail = null)
    {
        MercadoPagoEnabled = enabled;
        MercadoPagoAccessTokenEncrypted = accessTokenEncrypted;
        MercadoPagoPublicKey = publicKey;
        MercadoPagoWebhookSecretEncrypted = webhookSecretEncrypted;
        MercadoPagoMode = mode;
        MercadoPagoCollectorId = collectorId;
        MercadoPagoUserId = userId;
        MercadoPagoRefreshTokenEncrypted = refreshTokenEncrypted;
        MercadoPagoSellerEmail = sellerEmail;
        MercadoPagoAuthorizedAt = authorizedAt;
        MercadoPagoUpdatedAt = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }
}
