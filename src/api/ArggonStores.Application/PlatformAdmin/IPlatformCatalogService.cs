namespace ArggonStores.Application.PlatformAdmin;

public interface IPlatformCatalogService
{




    Task<PlatformProductDto?> UpdatePlatformProductAsync(
        Guid productId,
        UpdatePlatformProductRequest request,
        PlatformAuditActor actor,
        CancellationToken cancellationToken = default);
}
