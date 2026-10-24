namespace ArggonStores.Domain.Exceptions;

/// <summary>
/// Thrown when a store tries to edit or delete a catalog product or category that exists
/// but is owned by another store or by the Platform (issue #729). Controllers map it to 403.
/// </summary>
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
