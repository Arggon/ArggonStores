namespace ArggonStores.Shared.Store;

public record StoreSettingsDto
{
    public Guid StoreId { get; init; }
    public bool RequireIndependentApprover { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

public record UpdateStoreSettingsRequest
{
    public bool RequireIndependentApprover { get; set; }
}
