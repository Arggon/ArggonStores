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



    private static ProductDto MakeProduct(decimal stock = 10m, string unitType = "Unit")
        => CatalogTestFixtures.MakeProduct(name: "Manzanas", price: 5m, stock: stock, unitType: unitType);

    [Fact]
    public void Renders_WhenIsOpen_WithProductName()
    {
        var product = MakeProduct();
        var cut = Render<InventoryStockModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product));

        Assert.Contains("Editar stock: Manzanas", cut.Markup);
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

    [Fact]
    public void SaveStockFromModal_CommaGroupedInput_IsRejectedVisibly_RawTextPreserved_NoServiceCall()
    {
        var productId = Guid.NewGuid();
        var product = MakeProduct(stock: 10m) with { Id = productId };

        var cut = Render<InventoryStockModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product));








        cut.Find("input[type='number']").Input("1,5");
        cut.FindAll("button").First(b => b.TextContent.Contains("Guardar")).Click();

        _inventoryService.Verify(
            s => s.UpdateInventoryAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<UpdateInventoryDto>()),
            Times.Never);
        var input = cut.Find("input[type='number']");
        Assert.Equal("1,5", input.GetAttribute("value"));
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        var error = cut.Find("[data-testid='stock-modal-error']");
        Assert.Equal("alert", error.GetAttribute("role"));
        Assert.Contains("stock válido", error.TextContent);
        Assert.Equal(input.GetAttribute("aria-describedby"), error.GetAttribute("id"));
    }

    [Fact]
    public void SaveStockFromModal_EmptyInput_IsRejectedVisibly_NoServiceCall()
    {
        var product = MakeProduct(stock: 10m);

        var cut = Render<InventoryStockModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product));




        cut.Find("input[type='number']").Input("");
        cut.FindAll("button").First(b => b.TextContent.Contains("Guardar")).Click();

        _inventoryService.Verify(
            s => s.UpdateInventoryAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<UpdateInventoryDto>()),
            Times.Never);
        Assert.Equal("true", cut.Find("input[type='number']").GetAttribute("aria-invalid"));
        Assert.Contains("stock válido", cut.Find("[data-testid='stock-modal-error']").TextContent);
    }

    [Fact]
    public void SaveStockFromModal_NegativeInput_IsRejectedVisibly_NoServiceCall()
    {
        var product = MakeProduct(stock: 10m);

        var cut = Render<InventoryStockModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product));






        cut.Find("input[type='number']").Input("-5");
        cut.FindAll("button").First(b => b.TextContent.Contains("Guardar")).Click();

        _inventoryService.Verify(
            s => s.UpdateInventoryAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<UpdateInventoryDto>()),
            Times.Never);
        var input = cut.Find("input[type='number']");
        Assert.Equal("-5", input.GetAttribute("value"));
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        Assert.Contains("no puede ser negativo", cut.Find("[data-testid='stock-modal-error']").TextContent);
    }





    [Fact]
    public void Shown_RendersDialogSemantics_NamedByTheHeading()
    {
        var cut = Render<InventoryStockModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, MakeProduct()));

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Editar stock: Manzanas", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public void Shown_ActivatesTrapAndScrollLock_ReleasingOnHide()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = Render<InventoryStockModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, MakeProduct()));

        module.VerifyInvoke("activateDialog");
        JSInterop.VerifyNotInvoke("deactivateDialog");

        cut.Render(p => p.Add(c => c.IsOpen, false));

        module.VerifyInvoke("deactivateDialog");
    }

    [Fact]
    public async Task Escape_FromDocumentListener_Closes()
    {
        bool closed = false;
        var cut = Render<InventoryStockModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, MakeProduct())
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        await cut.InvokeAsync(() =>
            cut.FindComponent<ArggonStores.Web.Components.UI.ModalDialog>().Instance.OnEscape());

        Assert.True(closed);
    }

    [Fact]
    public void BackdropClick_Closes()
    {
        bool closed = false;
        var cut = Render<InventoryStockModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, MakeProduct())
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        cut.Find(".backdrop-blur-md").Click();

        Assert.True(closed);
    }
}
