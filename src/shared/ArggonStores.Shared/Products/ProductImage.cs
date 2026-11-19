namespace ArggonStores.Shared.Products;

/// <summary>
/// One image of a product, in display order. <see cref="Url"/> is the API-relative
/// path of the image bytes (e.g. <c>/api/product-images/{id}</c>); the Blazor client
/// resolves it against the API origin before rendering it in an <c>&lt;img&gt;</c>,
/// because the WASM host and the API are different origins in every deployment.
/// Image ids are immutable: replacing an image creates a new id, so a URL may be
/// cached for as long as the browser wants.
/// </summary>
public record ProductImageDto
{
    /// <summary>Unique identifier of the image.</summary>
    public Guid Id { get; init; }
    /// <summary>API-relative URL that serves the image bytes.</summary>
    public string Url { get; init; } = string.Empty;
    /// <summary>
    /// True for the product's primary (cover) image: the one the storefront listing
    /// renders. Exactly the first image of the ordered set.
    /// </summary>
    public bool IsPrimary { get; init; }
    /// <summary>Zero-based position in the product's image carousel.</summary>
    public int SortOrder { get; init; }
}

/// <summary>
/// One entry of the ordered image set sent by a product create or update request.
/// An entry with <see cref="Id"/> keeps that existing image; an entry without one is
/// a new upload carried by <see cref="ContentType"/> + <see cref="DataBase64"/>.
/// The list order defines the carousel order, and the first entry becomes the
/// primary image.
/// </summary>
public record ProductImageInputDto
{
    /// <summary>Existing image to keep, or null for a new upload.</summary>
    public Guid? Id { get; init; }
    /// <summary>Allowed content type of a new upload (see <see cref="ProductImageRules"/>).</summary>
    public string? ContentType { get; init; }
    /// <summary>Base64 encoding of the new image bytes; required when <see cref="Id"/> is null.</summary>
    public string? DataBase64 { get; init; }
}

/// <summary>
/// The single set of product-image rules, shared by the API validation and the POS
/// product form so both reject the same inputs with the same limits. Content types
/// are detected from the file signature, never trusted from the client: arbitrary
/// bytes served back with a client-chosen <c>Content-Type</c> would be an XSS vector
/// (SVG in particular is rejected by omission), and the API always stores the
/// detected type.
/// </summary>
public static class ProductImageRules
{
    /// <summary>Maximum number of images a product may carry ("between 1 and 8" when images are provided).</summary>
    public const int MaxImagesPerProduct = 8;

    /// <summary>Maximum decoded size of one image (2 MiB).</summary>
    public const int MaxImageBytes = 2 * 1024 * 1024;

    /// <summary>Content type for JPEG images.</summary>
    public const string JpegContentType = "image/jpeg";

    /// <summary>Content type for PNG images.</summary>
    public const string PngContentType = "image/png";

    /// <summary>Content type for WebP images.</summary>
    public const string WebPContentType = "image/webp";

    /// <summary>Accepted image content types (lowercase, canonical).</summary>
    public static readonly IReadOnlyList<string> AllowedContentTypes = [JpegContentType, PngContentType, WebPContentType];

    /// <summary>True when <paramref name="contentType"/> is one of <see cref="AllowedContentTypes"/>.</summary>
    public static bool IsAllowedContentType(string? contentType) =>
        contentType is not null
        && AllowedContentTypes.Any(allowed => string.Equals(allowed, contentType.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Detects the actual image type from its file signature, ignoring any declared
    /// content type. Returns null when the bytes are not a PNG, JPEG or WebP image.
    /// </summary>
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
