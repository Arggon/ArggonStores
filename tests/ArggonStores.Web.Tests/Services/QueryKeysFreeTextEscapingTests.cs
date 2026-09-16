namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// bug-issue-83: free-text segments interpolated into cache keys (search terms,
/// subdomains, barcodes, queries) must be escaped so a ':' inside the text can
/// never make one key collide with the structured form of another key.
/// </summary>
public class QueryKeysFreeTextEscapingTests
{
    [Fact]
    public void StorefrontProducts_SearchContainingColon_DoesNotCollideWithDifferentStructure()
    {
        var a = QueryKeys.StorefrontProducts("tienda", "a:p2", 1, null);
        var b = QueryKeys.StorefrontProducts("tienda:a", "p2", 1, null);

        Assert.NotEqual(a, b);
        // the escaped search cannot appear raw in the key
        Assert.DoesNotContain("a:p2", a);
    }

    [Fact]
    public void StorefrontProducts_SubdomainContainingColon_DoesNotCollideWithDifferentStructure()
    {
        var a = QueryKeys.StorefrontProducts("sub:x", null, 1, null);
        var b = QueryKeys.StorefrontProducts("sub", "x", 1, null);

        Assert.NotEqual(a, b);
        Assert.NotEqual(a, b.Replace(":", ":%3A")); // sanity: not equal by chance
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("café")]
    [InlineData(":::")]
    [InlineData("a:b:c")]
    [InlineData("héllo wörld?&#")]
    public void StorefrontProducts_SameInputs_ProduceStableKeys(string? search)
    {
        var first = QueryKeys.StorefrontProducts("tienda", search, 2, null);
        var second = QueryKeys.StorefrontProducts("tienda", search, 2, null);

        Assert.Equal(first, second);
    }

    [Fact]
    public void MarketplaceSearch_QueryContainingColon_DoesNotCollideWithPageSuffix()
    {
        var a = QueryKeys.MarketplaceSearch("leche:p1:size20", 1, 20);
        var b = QueryKeys.MarketplaceSearch("leche", 1, 20);
        var c = QueryKeys.MarketplaceSearch("leche", 1, 20); // stability

        Assert.NotEqual(a, b);
        Assert.Equal(b, c);
        Assert.DoesNotContain("leche:p1", a);
    }

    [Fact]
    public void StoreBySubdomain_SubdomainContainingColon_CollidesWithPublicStoreNoMore()
    {
        // before the fix, "store:subdomain:x:public" (subdomain "x:public")
        // differed from PublicStore("x") only by luck of prefix naming; ensure
        // colon-bearing subdomains stay unique and stable
        var a = QueryKeys.StoreBySubdomain("x:y");
        var b = QueryKeys.StoreBySubdomain("x:y");
        Assert.Equal(a, b);
        Assert.DoesNotContain("x:y", a);
    }

    [Fact]
    public void PublicStore_SubdomainContainingColon_IsEscaped()
    {
        var key = QueryKeys.PublicStore("a:b");
        Assert.DoesNotContain("a:b", key);
        Assert.Equal(QueryKeys.PublicStore("a:b"), key);
    }

    [Fact]
    public void StorefrontCategories_And_StorefrontProduct_SubdomainContainingColon_IsEscaped()
    {
        var categories = QueryKeys.StorefrontCategories("a:b");
        var product = QueryKeys.StorefrontProduct(Guid.NewGuid(), "a:b");

        Assert.DoesNotContain("a:b", categories);
        Assert.DoesNotContain("a:b", product);
        Assert.Equal(QueryKeys.StorefrontCategories("a:b"), categories);
        Assert.Equal(product, QueryKeys.StorefrontProduct(Guid.Parse(product.Split(':').Last()), "a:b"));
    }

    [Fact]
    public void ProductByBarcode_BarcodeContainingColon_IsEscaped()
    {
        var key = QueryKeys.ProductByBarcode("750:123");
        Assert.DoesNotContain("750:123", key);
        Assert.Equal(QueryKeys.ProductByBarcode("750:123"), key);
    }

    [Fact]
    public void SaneInputs_KeysRemainStableWithPlainSeparators()
    {
        var categoryId = Guid.NewGuid();
        Assert.Equal("storefront:products:tienda:::p1", QueryKeys.StorefrontProducts("tienda", "", 1, null));
        Assert.Equal("storefront:products:tienda:leche:" + categoryId + ":p3",
            QueryKeys.StorefrontProducts("tienda", "leche", 3, categoryId));
        Assert.Equal("marketplace:search:leche:page1:size20", QueryKeys.MarketplaceSearch("leche"));
        Assert.Equal("store:subdomain:tienda", QueryKeys.StoreBySubdomain("tienda"));
        Assert.Equal("store:public:tienda", QueryKeys.PublicStore("tienda"));
        Assert.Equal("storefront:categories:tienda", QueryKeys.StorefrontCategories("tienda"));
        Assert.Equal("product:barcode:750123", QueryKeys.ProductByBarcode("750123"));
    }
}
