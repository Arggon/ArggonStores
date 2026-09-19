namespace ArggonStores.Shared.Store;

public record StoreSettingsDto
{
    public Guid StoreId { get; init; }
    public bool RequireIndependentApprover { get; init; }
    public string? Timezone { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }

    // Commerce capability toggle (spec store-commerce-capabilities-140).
    public bool DeliveryEnabled { get; init; }

    public bool? MercadoPagoEnabled { get; init; }
    public bool MercadoPagoConfigured { get; init; }
    public string? MercadoPagoMode { get; init; }
    public string? MercadoPagoPublicKeyMasked { get; init; }
    public bool MercadoPagoOAuthConfigured { get; init; }
    public bool MercadoPagoOAuthNeedsReAuthorization { get; init; }
    public DateTime? MercadoPagoUpdatedAt { get; init; }
    public DateTime? MercadoPagoAuthorizedAt { get; init; }
}

public record UpdateStoreSettingsRequest
{
    public bool RequireIndependentApprover { get; set; }
    public string? Timezone { get; set; }

    // Null = unchanged, mirroring the MercadoPagoEnabled partial-update shape.
    public bool? DeliveryEnabled { get; set; }

    public bool? MercadoPagoEnabled { get; set; }
    public string? MercadoPagoAccessToken { get; set; }
    public string? MercadoPagoPublicKey { get; set; }
    public string? MercadoPagoWebhookSecret { get; set; }
    public string? MercadoPagoMode { get; set; }
    public string? MercadoPagoCollectorId { get; set; }
    public string? MercadoPagoUserId { get; set; }
}
