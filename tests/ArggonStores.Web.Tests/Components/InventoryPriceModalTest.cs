using ArggonStores.Web.Components.Inventory;
using Microsoft.Extensions.DependencyInjection;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Components;

public class InventoryPriceModalTest : BunitContext
{
    private readonly Mock<IStorePricingClientService> _pricingService;
    private readonly Mock<IAuthState> _authState;

    public InventoryPriceModalTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _pricingService = new Mock<IStorePricingClientService>();
        _authState = new Mock<IAuthState>();
        _authState.SetupGet(x => x.StoreId).Returns("11111111-1111-1111-1111-111111111111");

        Services.AddSingleton(_pricingService.Object);
        Services.AddSingleton(_authState.Object);
    }

    // Legacy local pinned name/barcode/stock defaults — the named args keep the
    // built ProductDto byte-identical (task-issue-36).
    private static ProductDto MakeProduct(decimal price = 15.50m)
        => CatalogTestFixtures.MakeProduct(name: "Naranjas", price: price, barcode: "789012", stock: 20m);

    [Fact]
    public void Renders_WhenIsOpen_WithProductName()
    {
        var product = MakeProduct();
        var cut = Render<InventoryPriceModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product));

        Assert.Contains("Editar precio: Naranjas", cut.Markup);
    }

    [Fact]
    public void Input_DoesNotRenderLiteralOnfocusAttribute()
    {
        var product = MakeProduct();
        var cut = Render<InventoryPriceModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product));

        Assert.DoesNotContain("onfocus=", cut.Markup);
    }

    [Fact]
    public void DisplaysCurrentPriceValue()
    {
        var product = MakeProduct(price: 25.75m);
        var cut = Render<InventoryPriceModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product));

        var input = cut.Find("input[type='number']");
        Assert.NotNull(input);
    }

    [Fact]
    public void SavePriceFromModal_CallsStoreService()
    {
        var productId = Guid.NewGuid();
        var storeId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var product = MakeProduct(price: 10m) with { Id = productId };

        _pricingService
            .Setup(s => s.UpdateStoreProductPriceAsync(storeId, productId, It.IsAny<UpdateStoreProductPriceRequest>()))
            .Returns(Task.CompletedTask);

        bool saved = false;
        var cut = Render<InventoryPriceModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product)
            .Add(c => c.OnPriceSaved, EventCallback.Factory.Create<decimal>(this, _ => saved = true)));

        cut.Find("input[type='number']").Input("20");
        cut.FindAll("button").First(b => b.TextContent.Contains("Guardar")).Click();

        _pricingService.Verify(s => s.UpdateStoreProductPriceAsync(storeId, productId, It.IsAny<UpdateStoreProductPriceRequest>()), Times.Once);
        Assert.True(saved);
    }

    [Fact]
    public void SavePriceFromModal_AmbiguousCommaInput_IsRejectedVisibly_RawTextPreserved_NoServiceCall()
    {
        var product = MakeProduct(price: 10m);

        var cut = Render<InventoryPriceModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, product));

        // Unified invalid-input feedback contract (spec invalid-input-feedback-144):
        // "1,5" is not canonical for a number input; the raw typed text stays in
        // the field, the inline role="alert" explains the rejection, the input is
        // flagged and linked via aria-invalid/aria-describedby, and no pricing
        // update fires.
        cut.Find("input[type='number']").Input("1,5");
        cut.FindAll("button").First(b => b.TextContent.Contains("Guardar")).Click();

        _pricingService.Verify(
            s => s.UpdateStoreProductPriceAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<UpdateStoreProductPriceRequest>()),
            Times.Never);
        var input = cut.Find("input[type='number']");
        Assert.Equal("1,5", input.GetAttribute("value"));
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        var error = cut.Find("[data-testid='price-modal-error']");
        Assert.Equal("alert", error.GetAttribute("role"));
        Assert.Contains("precio válido", error.TextContent);
        Assert.Equal(input.GetAttribute("aria-describedby"), error.GetAttribute("id"));
    }

    // --- Dialog semantics (composition of UI/ModalDialog) ---------------------
    // The full ARIA APG contract (trap, focus move-in/restore, scroll lock,
    // document-level Escape) lives in ModalDialogTest; these pin the composition.

    [Fact]
    public void Shown_RendersDialogSemantics_NamedByTheHeading()
    {
        var cut = Render<InventoryPriceModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, MakeProduct()));

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Editar precio: Naranjas", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public void Shown_ActivatesTrapAndScrollLock_ReleasingOnHide()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = Render<InventoryPriceModal>(p => p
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
        var cut = Render<InventoryPriceModal>(p => p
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
        var cut = Render<InventoryPriceModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Product, MakeProduct())
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        cut.Find(".backdrop-blur-md").Click();

        Assert.True(closed);
    }
}
