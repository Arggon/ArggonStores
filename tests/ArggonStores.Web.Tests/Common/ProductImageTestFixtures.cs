namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Builders for the product-image contract shared by every image test
/// (spec-product-images-147): the ordered image set on product DTOs and the raster
/// payloads an upload carries. Each call creates fresh instances; the caller owns
/// the returned objects.
/// </summary>
public static class ProductImageTestFixtures
{
    /// <summary>One image in the ordered set; <paramref name="index"/> is its sort position.</summary>
    public static ProductImageDto MakeImage(int index = 0, bool isPrimary = false, string? url = null)
    {
        var id = Guid.NewGuid();
        return new ProductImageDto
        {
            Id = id,
            Url = url ?? $"/api/product-images/{id}",
            IsPrimary = isPrimary,
            SortOrder = index,
        };
    }

    /// <summary>
    /// An ordered image set of <paramref name="count"/> images: the first one is the
    /// primary image, exactly as the API returns it.
    /// </summary>
    public static IReadOnlyList<ProductImageDto> MakeImages(int count) =>
        Enumerable.Range(0, count)
            .Select(index => MakeImage(index, isPrimary: index == 0))
            .ToList();

    /// <summary>
    /// Bytes carrying the PNG file signature (all <c>DetectContentType</c> needs), at
    /// least <paramref name="length"/> bytes long — sized to drive the 2 MiB limit.
    /// </summary>
    public static byte[] PngBytes(int length = 16)
    {
        var bytes = new byte[Math.Max(length, 8)];
        bytes[0] = 0x89;
        bytes[1] = (byte)'P';
        bytes[2] = (byte)'N';
        bytes[3] = (byte)'G';
        bytes[4] = 0x0D;
        bytes[5] = 0x0A;
        bytes[6] = 0x1A;
        bytes[7] = 0x0A;
        return bytes;
    }

    /// <summary>Non-raster bytes (a text document) that must be rejected by signature.</summary>
    public static byte[] InvalidImageBytes() =>
        "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>"u8.ToArray();
}
