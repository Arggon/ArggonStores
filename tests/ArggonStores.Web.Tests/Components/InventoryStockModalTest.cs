using ArggonStores.Web.Components.Inventory;
using Microsoft.Extensions.DependencyInjection;
using ArggonStores.Web.Tests.Common;
using static ArggonStores.Web.Tests.Common.CatalogTestFixtures;

namespace ArggonStores.Web.Tests.Components;

public class InventoryStockModalTest : BunitContext
{
    private readonly Mock<IStoreInventoryClientService> _inventoryService;
    private readonly Mock<IAuthState> _authState;

    public InventoryStockModalTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _inventoryService = new Mock<IStoreInventoryClientService>();
        _authState = new Mock<IAuthState>();
        _authState.SetupGet(x => x.StoreId).Returns("11111111-1111-1111-1111-111111111111");

        Services.AddSingleton(_inventoryService.Object);
        Services.AddSingleton(_authState.Object);
    }

    // Legacy local pinned name/price/stock defaults — the named args keep the
    // built ProductDto byte-identical (task-issue-36).
    private static ProductDto MakeProduct(decimal stock = 10m, string unitType = "Unit")
        => CatalogTestFixtures.MakeProduct(name: "Manzanas", price: 5m, stock: stock, unitType: unitType);

    [Fact]
    public void Renders_WhenIsOpen_WithProductName()
    {
        var product = MakeProduct();
        var cut = Render<InventoryStockModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product));

        Assert.Contains("Editar Stock: Manzanas", cut.Markup);
    }

    [Fact]
    public void Input_DoesNotRenderLiteralOnfocusAttribute()
    {
        var product = MakeProduct();
        var cut = Render<InventoryStockModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product));

        Assert.DoesNotContain("onfocus=", cut.Markup);
    }

    [Fact]
    public void DisplaysCurrentStockValue()
    {
        var product = MakeProduct(stock: 25m);
        var cut = Render<InventoryStockModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product));

        var input = cut.Find("input[type='number']");
        Assert.Contains("25", input.GetAttribute("value"));
    }

    [Fact]
    public void SaveStockFromModal_CallsStoreService()
    {
        var productId = Guid.NewGuid();
        var storeId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var product = MakeProduct(stock: 10m) with { Id = productId };

        _inventoryService
            .Setup(s => s.UpdateInventoryAsync(storeId, productId, It.IsAny<UpdateInventoryDto>()))
            .Returns(Task.CompletedTask);

        bool saved = false;
        var cut = Render<InventoryStockModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product)
            .Add(c => c.OnStockSaved, EventCallback.Factory.Create<decimal>(this, _ => saved = true)));

        cut.Find("input[type='number']").Input("20");
        cut.FindAll("button").First(b => b.TextContent.Contains("Guardar")).Click();

        _inventoryService.Verify(s => s.UpdateInventoryAsync(storeId, productId, It.IsAny<UpdateInventoryDto>()), Times.Once);
        Assert.True(saved);
    }
}
