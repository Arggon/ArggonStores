using System.Net;
using ArggonStores.Web.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class StorefrontPageTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStoreService> _storeService;
    private readonly Mock<IStorefrontService> _storefrontService;

    public StorefrontPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _storeService = new Mock<IStoreService>();
        _storeService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain },
                false, false, null, false));

        _storefrontService = new Mock<IStorefrontService>();
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicCartDto { Id = Guid.NewGuid() });

        Services.AddSingleton(_storeService.Object);
        Services.AddSingleton(_storefrontService.Object);
    }

    private static StorefrontProductDto MakeProduct(Guid? id = null, string name = "Manzanas", decimal price = 2.5m, bool inStock = true, decimal availableStock = 50)
    {
        return new StorefrontProductDto
        {
            Id = id ?? Guid.NewGuid(),
            Name = name,
            Barcode = "123456",
            Price = price,
            TaxRate = 0.13m,
            UnitType = "Unit",
            CategoryName = "Frutas",
            InStock = inStock,
            AvailableStock = availableStock,
        };
    }

    private void SetupProducts(params StorefrontProductDto[] products)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = products.ToList().AsReadOnly(),
                    TotalCount = products.Length,
                    PageSize = 24,
                },
                false, false, null, false));
    }

    [Fact]
    public void Renders_ProductsFromMockedService()
    {
        SetupProducts(MakeProduct(name: "Manzanas", price: 2.5m), MakeProduct(name: "Plátanos", price: 1.2m));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("Plátanos", cut.Markup);
        Assert.Contains("Mi Tienda", cut.Markup);
        Assert.Contains("$2.50", cut.Markup);
        Assert.Equal(2, cut.FindAll("article").Count);
    }

    [Fact]
    public void AddToCart_InvokesCartSyncService()
    {
        var product = MakeProduct(name: "Manzanas");
        SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.FindAll("button").First(b => b.TextContent.Contains("Agregar")).Click();

        cut.WaitForAssertion(() =>
            _storefrontService.Verify(s => s.CreateOrUpdateCartAsync(
                It.Is<CreateOrUpdateCartRequest>(r => r.Items.Count == 1 && r.Items[0].ProductId == product.Id),
                Subdomain, It.IsAny<CancellationToken>()), Times.Once));

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Find("aside").TextContent));
        Assert.Contains("$2.83", cut.Find("aside").TextContent);
    }

    [Fact]
    public void OutOfStockProduct_CannotBeAddedToCart()
    {
        var product = MakeProduct(name: "Manzanas Sin Stock", inStock: false, availableStock: 0);
        SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas Sin Stock", cut.Markup));

        Assert.Contains("Agotado", cut.Markup);
        Assert.Null(cut.FindAll("button").FirstOrDefault(b => b.TextContent.Contains("Agregar")));

        _storefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void CartSync_WhenServerReturns404_ResetsCartIdAndRetries()
    {
        var product = MakeProduct(name: "Manzanas");
        SetupProducts(product);

        var staleCartId = Guid.NewGuid();
        var retryCartId = Guid.NewGuid();
        _storefrontService
            .SetupSequence(s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicCartDto { Id = staleCartId })
            .ThrowsAsync(new ApiException((int)HttpStatusCode.NotFound, null, "Cart not found"))
            .ReturnsAsync(new PublicCartDto { Id = retryCartId });

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var addButton = () => cut.FindAll("button").First(b => b.TextContent.Contains("Agregar"));
        addButton().Click();
        cut.WaitForAssertion(() =>
            _storefrontService.Verify(s => s.CreateOrUpdateCartAsync(
                It.Is<CreateOrUpdateCartRequest>(r => r.CartId == null),
                Subdomain, It.IsAny<CancellationToken>()), Times.Once));

        addButton().Click();

        cut.WaitForAssertion(() =>
            _storefrontService.Verify(s => s.CreateOrUpdateCartAsync(
                It.Is<CreateOrUpdateCartRequest>(r => r.CartId == staleCartId),
                Subdomain, It.IsAny<CancellationToken>()), Times.Once));
        _storefrontService.Verify(s => s.CreateOrUpdateCartAsync(
            It.Is<CreateOrUpdateCartRequest>(r => r.CartId == null),
            Subdomain, It.IsAny<CancellationToken>()), Times.Exactly(2));
        _storefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(3));
        Assert.DoesNotContain("Error al sincronizar el carrito", cut.Markup);
    }

    [Fact]
    public void CartSync_WhenServerReturnsNon404Error_DoesNotResetOrRetry()
    {
        var product = MakeProduct(name: "Manzanas");
        SetupProducts(product);

        var cartId = Guid.NewGuid();
        _storefrontService
            .SetupSequence(s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicCartDto { Id = cartId })
            .ThrowsAsync(new ApiException((int)HttpStatusCode.InternalServerError, null, "Server error"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var addButton = () => cut.FindAll("button").First(b => b.TextContent.Contains("Agregar"));
        addButton().Click();
        cut.WaitForAssertion(() =>
            _storefrontService.Verify(s => s.CreateOrUpdateCartAsync(
                It.Is<CreateOrUpdateCartRequest>(r => r.CartId == null),
                Subdomain, It.IsAny<CancellationToken>()), Times.Once));

        addButton().Click();

        cut.WaitForAssertion(() =>
            _storefrontService.Verify(s => s.CreateOrUpdateCartAsync(
                It.Is<CreateOrUpdateCartRequest>(r => r.CartId == cartId),
                Subdomain, It.IsAny<CancellationToken>()), Times.Once));
        cut.WaitForAssertion(() => Assert.Contains("Error al sincronizar el carrito", cut.Markup));
        _storefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
        _storefrontService.Verify(s => s.CreateOrUpdateCartAsync(
            It.Is<CreateOrUpdateCartRequest>(r => r.CartId == null),
            Subdomain, It.IsAny<CancellationToken>()), Times.Once);
    }
}
