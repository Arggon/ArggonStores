using ArggonStores.Shared.Products;

namespace ArggonStores.Tests.Shared;

/// <summary>
/// Unit tests for the shared <see cref="ProductImageRules"/>: the file-signature detection
/// that the API (and the POS form) use as the single source of truth for accepted images.
/// </summary>
public class ProductImageRulesTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Fact]
    public void DetectContentType_PngSignature_ReturnsPng()
    {
        byte[] bytes = [.. PngSignature, 0x00, 0x01, 0x02];

        Assert.Equal(ProductImageRules.PngContentType, ProductImageRules.DetectContentType(bytes));
    }

    [Fact]
    public void DetectContentType_JpegSignature_ReturnsJpeg()
    {
        byte[] bytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];

        Assert.Equal(ProductImageRules.JpegContentType, ProductImageRules.DetectContentType(bytes));
    }

    [Fact]
    public void DetectContentType_WebpSignature_ReturnsWebp()
    {
        byte[] bytes = [.. "RIFF"u8, 0x24, 0x00, 0x00, 0x00, .. "WEBP"u8, 0x56, 0x50, 0x38];

        Assert.Equal(ProductImageRules.WebPContentType, ProductImageRules.DetectContentType(bytes));
    }

    [Fact]
    public void DetectContentType_UnknownBytes_ReturnsNull()
    {
        var bytes = "this is plainly not an image"u8;

        Assert.Null(ProductImageRules.DetectContentType(bytes));
    }

    [Fact]
    public void DetectContentType_SvgText_ReturnsNull()
    {
        // SVG is deliberately rejected: it can carry script, so it is not a safe image type.
        var bytes = "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8;

        Assert.Null(ProductImageRules.DetectContentType(bytes));
    }

    [Fact]
    public void DetectContentType_TruncatedPngSignature_ReturnsNull()
    {
        // One byte short of the 8-byte PNG signature must never be accepted.
        var truncated = PngSignature[..7];

        Assert.Null(ProductImageRules.DetectContentType(truncated));
    }

    [Fact]
    public void DetectContentType_EmptyInput_ReturnsNull()
    {
        Assert.Null(ProductImageRules.DetectContentType(ReadOnlySpan<byte>.Empty));
    }

    [Theory]
    [InlineData(ProductImageRules.PngContentType, true)]
    [InlineData(ProductImageRules.JpegContentType, true)]
    [InlineData(ProductImageRules.WebPContentType, true)]
    [InlineData(" image/png ", true)]
    [InlineData("IMAGE/PNG", true)]
    [InlineData("image/gif", false)]
    [InlineData("image/svg+xml", false)]
    [InlineData("image/jpg", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsAllowedContentType_MatchesOnlyTheSupportedTypes(string? contentType, bool expected)
    {
        Assert.Equal(expected, ProductImageRules.IsAllowedContentType(contentType));
    }
}
