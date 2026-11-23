using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using ArggonStores.Web.Components.Inventory;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;












[Collection(nameof(CultureSensitiveCollection))]
public class InventoryPriceModalCultureTest : BunitContext
{
    private const string StoreId = "11111111-1111-1111-1111-111111111111";

    private readonly Mock<IStorePricingClientService> _pricingService = new();
    private readonly Mock<IAuthState> _authState = new();

    public InventoryPriceModalCultureTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _authState.SetupGet(x => x.StoreId).Returns(StoreId);

        Services.AddSingleton(_pricingService.Object);
        Services.AddSingleton(_authState.Object);
    }

    private IRenderedComponent<InventoryPriceModal> RenderModal(decimal price)
    {
        var product = CatalogTestFixtures.MakeProduct(name: "Naranjas", price: price, barcode: "789012", stock: 20m);
        return Render<InventoryPriceModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product));
    }

    private void Save(IRenderedComponent<InventoryPriceModal> cut)
        => cut.FindAll("button").First(b => b.TextContent.Contains("Guardar")).Click();

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void PriceInput_UnderCommaDecimalCulture_RendersCanonicalValueAndAttributes(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            var cut = RenderModal(price: 15.5m);

            var input = cut.Find("input[type='number']");
            Assert.Equal("15.5", input.GetAttribute("value"));
            Assert.Equal("0.01", input.GetAttribute("step"));
            Assert.Equal("0", input.GetAttribute("min"));
        });
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void PriceInput_DotDecimal_PersistsTypedValue(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            UpdateStoreProductPriceRequest? captured = null;
            _pricingService
                .Setup(s => s.UpdateStoreProductPriceAsync(
                    It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<UpdateStoreProductPriceRequest>(), It.IsAny<CancellationToken>()))
                .Callback<Guid, Guid, UpdateStoreProductPriceRequest, CancellationToken>((_, _, request, _) => captured = request)
                .Returns(Task.CompletedTask);

            var cut = RenderModal(price: 10m);
            cut.Find("input[type='number']").Input("10.5");
            Save(cut);

            Assert.NotNull(captured);
            Assert.Equal(10.5m, captured!.Price);
        });
    }

    [Fact]
    public void PriceInput_AmbiguousCommaDecimal_IsRejectedVisibly()
    {
        TestCultureScope.Run("es-AR", () =>
        {
            var cut = RenderModal(price: 10m);



            cut.Find("input[type='number']").Input("1,5");
            Save(cut);

            _pricingService.Verify(
                s => s.UpdateStoreProductPriceAsync(
                    It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<UpdateStoreProductPriceRequest>(), It.IsAny<CancellationToken>()),
                Times.Never);

            var input = cut.Find("input[type='number']");
            Assert.Equal("true", input.GetAttribute("aria-invalid"));
            Assert.Contains("precio válido", cut.Find("[data-testid='price-modal-error']").TextContent);
        });
    }

    [Fact]
    public void PriceInput_EmptyText_IsRejectedVisibly()
    {
        var cut = RenderModal(price: 10m);

        cut.Find("input[type='number']").Input("");
        Save(cut);

        _pricingService.Verify(
            s => s.UpdateStoreProductPriceAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<UpdateStoreProductPriceRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Contains("precio válido", cut.Find("[data-testid='price-modal-error']").TextContent);
    }
}
