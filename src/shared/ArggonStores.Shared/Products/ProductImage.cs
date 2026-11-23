namespace ArggonStores.Shared.Products;









public record ProductImageDto
{

    public Guid Id { get; init; }

    public string Url { get; init; } = string.Empty;




    public bool IsPrimary { get; init; }

    public int SortOrder { get; init; }
}








public record ProductImageInputDto
{

    public Guid? Id { get; init; }

    public string? ContentType { get; init; }

    public string? DataBase64 { get; init; }
}









public static class ProductImageRules
{

    public const int MaxImagesPerProduct = 8;


    public const int MaxImageBytes = 2 * 1024 * 1024;


    public const string JpegContentType = "image/jpeg";


    public const string PngContentType = "image/png";


    public const string WebPContentType = "image/webp";


    public static readonly IReadOnlyList<string> AllowedContentTypes = [JpegContentType, PngContentType, WebPContentType];


    public static bool IsAllowedContentType(string? contentType) =>
        contentType is not null
        && AllowedContentTypes.Any(allowed => string.Equals(allowed, contentType.Trim(), StringComparison.OrdinalIgnoreCase));





    public static string? DetectContentType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 8
            && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
        {
            return PngContentType;
        }

        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return JpegContentType;
        }

        if (bytes.Length >= 12
            && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
            && bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P')
        {
            return WebPContentType;
        }

        return null;
    }
}
