namespace ArggonStores.Domain.Entities;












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


    public byte[] Data { get; private set; } = [];


    public string ContentType { get; private set; } = string.Empty;


    public int SortOrder { get; private set; }

    public DateTime CreatedAt { get; private set; }


    public void SetSortOrder(int sortOrder) => SortOrder = sortOrder;
}
