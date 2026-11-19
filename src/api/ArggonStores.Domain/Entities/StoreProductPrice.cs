using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

public class StoreProductPrice : ITenantScoped
{
    public Guid Id { get; set; }
    public Guid StoreId { get; set; }
    public Guid ProductId { get; set; }
    public decimal Price { get; set; }
    public DateTime UpdatedAt { get; set; }
}
