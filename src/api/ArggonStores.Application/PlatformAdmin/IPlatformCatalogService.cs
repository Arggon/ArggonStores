namespace ArggonStores.Application.PlatformAdmin;

public interface IPlatformCatalogService
{
    /// <summary>
    /// Updates a <c>OwnerType.Platform</c> product and writes one insert-only <c>PlatformAudit</c>
    /// row in the same transaction (#1093 S4 / A6). Store-owned rows are rejected.
    /// </summary>
    Task<PlatformProductDto?> UpdatePlatformProductAsync(
        Guid productId,
        UpdatePlatformProductRequest request,
        PlatformAuditActor actor,
        CancellationToken cancellationToken = default);
}
