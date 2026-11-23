namespace ArggonStores.Domain.Tenancy;





public interface ITenantScoped
{
    Guid StoreId { get; }
}
