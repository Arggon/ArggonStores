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

        // "1,5" is not a canonical number-input value; an invariant parse with
        // NumberStyles.Number would read it as 15 and save 15 units of stock.
        // The unified invalid-input feedback contract (spec
        // invalid-input-feedback-144): the raw typed text stays in the field so
        // the user can correct it — never the old silent revert to "10" — the
        // inline role="alert" explains the rejection, and no inventory update
        // fires.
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

        // An empty commit on this save-guarded modal is a parse rejection under
        // the unified contract (spec invalid-input-feedback-144): visible inline
        // feedback, no mutation, no service call.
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

        // The domain refuses negative stock (StoreInventory.SetStock); the modal
        // surfaces that refusal client-side with the same visible inline error
        // instead of letting it become a swallowed server-side failure (spec
        // invalid-input-feedback-144: out-of-domain values are rejected, not
        // clamped, where clamping is not the domain behavior).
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

    // --- Dialog semantics (composition of UI/ModalDialog) ---------------------
    // The full ARIA APG contract (trap, focus move-in/restore, scroll lock,
    // document-level Escape) lives in ModalDialogTest; these pin the composition.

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
