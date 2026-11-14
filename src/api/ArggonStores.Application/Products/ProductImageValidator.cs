using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Products;

namespace ArggonStores.Application.Products;

/// <summary>
/// One planned entry of a product's ordered image set after validation.
/// <see cref="ExistingImageId"/> is set for a kept image (its bytes stay untouched);
/// otherwise <see cref="ContentType"/> and <see cref="Data"/> carry a validated new upload.
/// </summary>
internal sealed record PlannedProductImageEntry(Guid? ExistingImageId, string ContentType, byte[] Data);

/// <summary>
/// Applies the shared <see cref="ProductImageRules"/> to the image entries of a product
/// create/update request: count, base64 decoding, decoded size, allowed content type and
/// magic-byte detection (the declared type must match the bytes). Every violation is a
/// <see cref="DomainValidationException"/>, which the existing products controller maps to
/// HTTP 400 before anything is persisted.
/// </summary>
internal static class ProductImageValidator
{
    private const string ContentTypeMessage =
        "The image content type must be image/jpeg, image/png or image/webp.";
    private const string UnsupportedBytesMessage =
        "The image data is not a supported image. Only JPEG, PNG and WebP are allowed.";

    /// <summary>
    /// Validates the image set of a create request. A null/empty list means the product
    /// is created without images; entries must be new uploads (no existing image ids).
    /// </summary>
    /// <exception cref="DomainValidationException">When any image rule is violated.</exception>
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

    /// <summary>
    /// Validates the non-empty ordered image set of an update request. Entries with an
    /// <see cref="ProductImageInputDto.Id"/> keep that image; entries without one are new
    /// uploads. Duplicate ids are rejected here; ownership of each id is checked by the
    /// caller against the product's stored images.
    /// </summary>
    /// <exception cref="DomainValidationException">When any image rule is violated.</exception>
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

        // Content types are detected from the file signature, never trusted from the
        // client: serving client-chosen bytes back as an image would be an XSS vector.
        if (!string.Equals(detectedContentType, image.ContentType!.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new DomainValidationException("The image data does not match its declared content type.");

        return new PlannedProductImageEntry(null, detectedContentType, data);
    }
}
