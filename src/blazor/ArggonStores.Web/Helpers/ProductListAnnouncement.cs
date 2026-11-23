using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Helpers;








public static class ProductListAnnouncement
{























    public static string BuildProductListAnnouncement(
        int productCount,
        string? searchTerm,
        Guid? selectedCategoryId,
        IReadOnlyList<StorefrontCategoryDto> categories)
    {




        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            return $"Mostrando resultados para '{searchTerm.Trim()}' ({productCount}).";
        }

        if (selectedCategoryId is null)
        {
            return $"Mostrando todos los productos ({productCount}).";
        }







        var categoryName = categories.FirstOrDefault(c => c.Id == selectedCategoryId)?.Name;
        if (categoryName is null)
        {
            return $"Productos filtrados por categoría ({productCount}).";
        }



        var productWord = productCount == 1 ? "producto" : "productos";
        return $"{productCount} {productWord} en la categoría {categoryName}.";
    }
}
