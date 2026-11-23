namespace ArggonStores.Domain.Exceptions;





public class CatalogOwnershipException : Exception
{
    public CatalogOwnershipException(string entity, Guid id)
        : base($"{entity} {id} is not owned by the caller's store.")
    {
        Entity = entity;
        EntityId = id;
    }

    public string Entity { get; }
    public Guid EntityId { get; }
}
