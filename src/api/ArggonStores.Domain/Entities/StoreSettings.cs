namespace ArggonStores.Domain.Entities;

public class StoreSettings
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
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    public void UpdateRequireIndependentApprover(bool value)
    {
        RequireIndependentApprover = value;
        UpdatedAt = DateTime.UtcNow;
    }
}
