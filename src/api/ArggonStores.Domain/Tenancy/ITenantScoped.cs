namespace ArggonStores.Domain.Tenancy;

/// <summary>
/// Marker for store-owned entities that will receive an EF Core global query filter
/// (ADR-0008 Phase 2b / #1006 S2). Not applied to entity types in S1.
/// </summary>
public interface ITenantScoped
{
    Guid StoreId { get; }
}
