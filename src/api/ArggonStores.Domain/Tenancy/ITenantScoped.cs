namespace ArggonStores.Domain.Tenancy;

/// <summary>
/// Marker for store-owned entities that receive an EF Core global query filter
/// (ADR-0008 Phase 2b / #1006 S2) driven by <see cref="ITenantContext"/>.
/// </summary>
public interface ITenantScoped
{
    Guid StoreId { get; }
}
