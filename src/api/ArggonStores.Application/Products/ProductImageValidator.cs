using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Products;

namespace ArggonStores.Application.Products;






internal sealed record PlannedProductImageEntry(Guid? ExistingImageId, string ContentType, byte[] Data);








internal static class ProductImageValidator
{
    private const string ContentTypeMessage =
        "The image content type must be image/jpeg, image/png or image/webp.";
    private const string UnsupportedBytesMessage =
        "The image data is not a supported image. Only JPEG, PNG and WebP are allowed.";






    public static List<PlannedProductImageEntry> ValidateCreateImages(List<ProductImageInputDto>? images)
    {
        if (images is null || images.Count == 0)
            return [];

        ThrowIfTooMany(images);

        var entries = new List<PlannedProductImageEntry>(images.Count);
        foreach (var image in images)
        {
            if (image.Id is not null)
                throw new DomainValidationException("New products cannot reference existing images.");

            entries.Add(ValidateUpload(image));
        }

        return entries;
    }








    public static List<PlannedProductImageEntry> ValidateUpdateImages(List<ProductImageInputDto> images)
    {
        ThrowIfTooMany(images);

        var entries = new List<PlannedProductImageEntry>(images.Count);
        var seenIds = new HashSet<Guid>();
        foreach (var image in images)
        {
            if (image.Id is { } imageId)
            {
                if (!seenIds.Add(imageId))
                    throw new DomainValidationException("The same image cannot appear more than once.");

                entries.Add(new PlannedProductImageEntry(imageId, string.Empty, []));
                continue;
            }

            entries.Add(ValidateUpload(image));
        }

        return entries;
    }

    private static void ThrowIfTooMany(List<ProductImageInputDto> images)
    {
        if (images.Count > ProductImageRules.MaxImagesPerProduct)
        {
            throw new DomainValidationException(
                $"A product can have at most {ProductImageRules.MaxImagesPerProduct} images.");
        }
    }

    private static PlannedProductImageEntry ValidateUpload(ProductImageInputDto image)
    {
        if (!ProductImageRules.IsAllowedContentType(image.ContentType))
            throw new DomainValidationException(ContentTypeMessage);

        if (string.IsNullOrWhiteSpace(image.DataBase64))
            throw new DomainValidationException("The image data is required.");

        byte[] data;
        try
        {
            data = Convert.FromBase64String(image.DataBase64);
        }
        catch (FormatException)
        {
            throw new DomainValidationException("The image data is not valid base64.");
        }

        if (data.Length == 0)
            throw new DomainValidationException("The image data is required.");

        if (data.Length > ProductImageRules.MaxImageBytes)
        {
            throw new DomainValidationException(
                $"Each image must be at most {ProductImageRules.MaxImageBytes / (1024 * 1024)} MiB.");
        }

        var detectedContentType = ProductImageRules.DetectContentType(data);
        if (detectedContentType is null)
            throw new DomainValidationException(UnsupportedBytesMessage);



        if (!string.Equals(detectedContentType, image.ContentType!.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new DomainValidationException("The image data does not match its declared content type.");

        return new PlannedProductImageEntry(null, detectedContentType, data);
    }
}
