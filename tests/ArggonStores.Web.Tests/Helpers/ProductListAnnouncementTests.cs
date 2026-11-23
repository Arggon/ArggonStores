using ArggonStores.Shared.Products;
using ArggonStores.Web.Helpers;

namespace ArggonStores.Web.Tests.Helpers;








public class ProductListAnnouncementTests
{
    private static readonly Guid FrutasId = Guid.NewGuid();
    private static readonly Guid LacteosId = Guid.NewGuid();

    private static List<StorefrontCategoryDto> Categories() =>
    [
        new() { Id = FrutasId, Name = "Frutas" },
        new() { Id = LacteosId, Name = "Lácteos" },
    ];

    [Theory]
    [InlineData("man", 1, "Mostrando resultados para 'man' (1).")]
    [InlineData("man", 12, "Mostrando resultados para 'man' (12).")]
    [InlineData("queso", 0, "Mostrando resultados para 'queso' (0).")]
    public void ActiveSearch_AnnouncesResultsForTerm_WithCount(string term, int count, string expected)
    {
        Assert.Equal(expected, ProductListAnnouncement.BuildProductListAnnouncement(
            count, term, FrutasId, Categories()));
    }



    [Fact]
    public void ActiveSearch_TakesPrecedenceOverCategoryWording()
    {
        Assert.Equal(
            "Mostrando resultados para 'man' (1).",
            ProductListAnnouncement.BuildProductListAnnouncement(
                1, "man", FrutasId, Categories()));
    }



    [Theory]
    [InlineData("  man  ", "Mostrando resultados para 'man' (3).")]
    [InlineData("man\t", "Mostrando resultados para 'man' (3).")]
    public void ActiveSearch_TrimsTermInAnnouncement(string term, string expected)
    {
        Assert.Equal(expected, ProductListAnnouncement.BuildProductListAnnouncement(
            3, term, null, Categories()));
    }

    [Theory]
    [InlineData(null, 1, "Mostrando todos los productos (1).")]
    [InlineData("", 7, "Mostrando todos los productos (7).")]
    [InlineData("   ", 7, "Mostrando todos los productos (7).")]
    public void NoActiveSearch_AndNoCategory_AnnouncesAllProducts(string? term, int count, string expected)
    {
        Assert.Equal(expected, ProductListAnnouncement.BuildProductListAnnouncement(
            count, term, null, Categories()));
    }

    [Theory]
    [InlineData(1, "1 producto en la categoría Frutas.")]
    [InlineData(2, "2 productos en la categoría Frutas.")]
    [InlineData(0, "0 productos en la categoría Frutas.")]
    public void NamedCategory_CountAgreesWithNoun(int count, string expected)
    {
        Assert.Equal(expected, ProductListAnnouncement.BuildProductListAnnouncement(
            count, "", FrutasId, Categories()));
    }

    [Fact]
    public void NamedCategory_AccentsAndWhitespaceInNameArePreserved()
    {
        Assert.Equal(
            "5 productos en la categoría Lácteos.",
            ProductListAnnouncement.BuildProductListAnnouncement(
                5, "", LacteosId, Categories()));
    }



    [Theory]
    [InlineData(3, "Productos filtrados por categoría (3).")]
    [InlineData(0, "Productos filtrados por categoría (0).")]
    public void UnknownCategoryId_FallsBackToGenericFilteredWording(int count, string expected)
    {
        Assert.Equal(expected, ProductListAnnouncement.BuildProductListAnnouncement(
            count, "", Guid.NewGuid(), Categories()));
    }






    [Fact]
    public void SameNameDistinctIdCategories_ProduceIdenticalText_AcceptedBehavior()
    {
        var duplicate = new StorefrontCategoryDto { Id = Guid.NewGuid(), Name = "Frutas" };
        var categories = new List<StorefrontCategoryDto>
        {
            new() { Id = FrutasId, Name = "Frutas" },
            duplicate,
        };

        var byOriginalId = ProductListAnnouncement.BuildProductListAnnouncement(1, "", FrutasId, categories);
        var byDuplicateId = ProductListAnnouncement.BuildProductListAnnouncement(1, "", duplicate.Id, categories);

        Assert.Equal("1 producto en la categoría Frutas.", byOriginalId);
        Assert.Equal(byOriginalId, byDuplicateId);
    }
}
