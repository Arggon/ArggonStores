namespace ArggonStores.Web.Tests.Common;







public static class ProductImageTestFixtures
{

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





    public static IReadOnlyList<ProductImageDto> MakeImages(int count) =>
        Enumerable.Range(0, count)
            .Select(index => MakeImage(index, isPrimary: index == 0))
            .ToList();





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


    public static byte[] InvalidImageBytes() =>
        "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>"u8.ToArray();
}
