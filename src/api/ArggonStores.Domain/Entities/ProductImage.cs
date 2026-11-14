namespace ArggonStores.Domain.Entities;

/// <summary>
/// One binary image of a product, in carousel order (<see cref="SortOrder"/> 0 is the
/// primary image). The bytes live in PostgreSQL instead of a filesystem or blob store:
/// the deployment has ephemeral API replicas and no blob storage configured, so every
/// replica must be able to serve the same bytes from the database.
/// </summary>
/// <remarks>
/// Images are immutable: changing a product's images replaces rows (new ids), which is
/// why the bytes endpoint may cache a response forever. The only mutation is
/// <see cref="SetSortOrder"/>, used by the ordered-replace flow on product update.
/// </remarks>
public class ProductImage
{
    public ProductImage()
    {
    }

    public ProductImage(Guid id, Guid productId, byte[] data, string contentType, int sortOrder, DateTime createdAt)
    {
        Id = id;
        ProductId = productId;
        Data = data;
        ContentType = contentType;
        SortOrder = sortOrder;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid ProductId { get; private set; }

    /// <summary>Raw image bytes (JPEG, PNG or WebP, validated by the API before persisting).</summary>
    public byte[] Data { get; private set; } = [];

    /// <summary>Canonical content type detected from the file signature (e.g. <c>image/png</c>).</summary>
    public string ContentType { get; private set; } = string.Empty;

    /// <summary>Zero-based carousel position; 0 marks the primary image.</summary>
    public int SortOrder { get; private set; }

    public DateTime CreatedAt { get; private set; }

    /// <summary>Moves the image to a new carousel position during an ordered replace.</summary>
    public void SetSortOrder(int sortOrder) => SortOrder = sortOrder;
}
