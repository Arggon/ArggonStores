using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

public class StoreProduct : ITenantScoped
{
    public Guid Id { get; set; }
    public Guid StoreId { get; set; }
    public Guid ProductId { get; set; }
    public DateTime AddedAt { get; set; }
    public bool IsActive { get; set; } = true;

    public Product? Product { get; set; }
}
