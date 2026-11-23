using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;






public sealed record ProductImageReference(Guid Id, Guid ProductId, string ContentType, int SortOrder);


public sealed record ProductImageContent(Guid Id, string ContentType, byte[] Data);






public interface IProductImageRepository
{




    Task<List<ProductImageReference>> GetReferencesByProductIdsAsync(List<Guid> productIds, CancellationToken cancellationToken = default);





    Task<List<ProductImage>> GetByProductIdAsync(Guid productId, CancellationToken cancellationToken = default);


    Task<ProductImageContent?> GetContentAsync(Guid imageId, CancellationToken cancellationToken = default);

    Task AddAsync(ProductImage image, CancellationToken cancellationToken = default);

    void RemoveRange(IEnumerable<ProductImage> images);
}
