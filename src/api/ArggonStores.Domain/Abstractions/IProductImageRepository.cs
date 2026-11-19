using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

/// <summary>
/// Lightweight projection of a product image (no <c>Data</c> bytes) used by the product
/// read paths, which only need the id, order and declared content type to map DTOs.
/// Keeping the bytes out of these queries is what makes list endpoints cheap.
/// </summary>
public sealed record ProductImageReference(Guid Id, Guid ProductId, string ContentType, int SortOrder);

/// <summary>One image's bytes plus the content type they must be served with.</summary>
public sealed record ProductImageContent(Guid Id, string ContentType, byte[] Data);

/// <summary>
/// Persistence for product images. Bytes are stored in PostgreSQL (see
/// <see cref="ProductImage"/>); reads use <see cref="ProductImageReference"/> projections
/// so product list/detail paths never load the binary payloads.
/// </summary>
public interface IProductImageRepository
{
    /// <summary>
    /// References of every image of the given products, ordered by product and then
    /// carousel position. Empty list/input is a no-op (no query).
    /// </summary>
    Task<List<ProductImageReference>> GetReferencesByProductIdsAsync(List<Guid> productIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tracked images of one product (at most the per-product maximum), used by the
    /// ordered-replace flow to delete, reorder and keep existing rows.
    /// </summary>
    Task<List<ProductImage>> GetByProductIdAsync(Guid productId, CancellationToken cancellationToken = default);

    /// <summary>Bytes and content type of one image, or null when the id is unknown.</summary>
    Task<ProductImageContent?> GetContentAsync(Guid imageId, CancellationToken cancellationToken = default);

    Task AddAsync(ProductImage image, CancellationToken cancellationToken = default);

    void RemoveRange(IEnumerable<ProductImage> images);
}
