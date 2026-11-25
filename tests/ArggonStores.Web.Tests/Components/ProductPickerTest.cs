using ArggonStores.Shared.Products;
using ArggonStores.Web.Components;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class ProductPickerTest : BunitContext
{
    private readonly Mock<IProductService> _productService = new();
    private readonly Mock<IStoreProductClientService> _storeService = new();

    public ProductPickerTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        Services.AddSingleton(_productService.Object);
        Services.AddSingleton(_storeService.Object);
    }

    private static ProductCatalogDto MakeCatalogProduct(string name, string barcode = "") => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Barcode = barcode,
        UnitType = "Unit",
    };

    private void SetupCatalog(params ProductCatalogDto[] products)
    {
        _productService
            .Setup(s => s.GetCatalogAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductCatalogDto>>(
                new PaginatedResponse<ProductCatalogDto>
                {
                    Items = products,
                    Page = 1,
                    PageSize = 100,
                    TotalCount = products.Length,
                }, false, false, null, false));
    }

    private IRenderedComponent<ProductPicker> RenderOpen(Action? onClose = null)
    {
        SetupCatalog(MakeCatalogProduct("Arroz", "7790001"));
        return Render<ProductPicker>(p =>
        {
            p.Add(c => c.IsOpen, true)
             .Add(c => c.StoreId, Guid.NewGuid());
            if (onClose is not null)
            {
                p.Add(c => c.OnClose, EventCallback.Factory.Create(this, onClose));
            }
        });
    }

    [Fact]
    public void Open_IconOnlyCloseButton_AndSearchInput_HaveAccessibleNames()
    {
        var cut = RenderOpen();

        var close = cut.Find("button[aria-label='Cerrar']");
        Assert.Equal("close", close.QuerySelector("span.material-symbols-outlined")?.TextContent.Trim());
        var search = cut.Find("input[placeholder='Buscar por nombre o código de barras...']");
        Assert.Equal("Buscar por nombre o código de barras", search.GetAttribute("aria-label"));
    }

    [Fact]
    public void Open_LoadsCatalog_AndRendersProducts()
    {
        var cut = RenderOpen();

        cut.WaitForAssertion(() => Assert.Contains("Arroz", cut.Markup));
        Assert.Contains("Catálogo global de productos", cut.Markup);
    }

    [Fact]
    public void Cancel_Click_FiresOnClose()
    {
        var closed = false;
        var cut = RenderOpen(onClose: () => closed = true);

        cut.FindAll("button").First(b => b.TextContent.Trim() == "Cancelar").Click();

        Assert.True(closed);
    }


    [Fact]
    public void Shown_RendersDialogSemantics_NamedByTheHeading()
    {
        var cut = RenderOpen();

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Catálogo global de productos", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public void Shown_ActivatesTrapAndScrollLock_ReleasingOnHide()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = RenderOpen();

        module.VerifyInvoke("activateDialog");
        JSInterop.VerifyNotInvoke("deactivateDialog");

        cut.Render(p => p.Add(c => c.IsOpen, false));

        module.VerifyInvoke("deactivateDialog");
    }

    [Fact]
    public async Task Escape_FromDocumentListener_Closes()
    {
        var closed = false;
        var cut = RenderOpen(onClose: () => closed = true);

        await cut.InvokeAsync(() =>
            cut.FindComponent<ArggonStores.Web.Components.UI.ModalDialog>().Instance.OnEscape());

        Assert.True(closed);
    }

    [Fact]
    public void BackdropClick_Closes()
    {
        var closed = false;
        var cut = RenderOpen(onClose: () => closed = true);

        cut.Find(".backdrop-blur-md").Click();

        Assert.True(closed);
    }

    [Fact]
    public void PanelInteraction_DoesNotClose()
    {
        var closed = false;
        var cut = RenderOpen(onClose: () => closed = true);

        cut.WaitForAssertion(() => Assert.Contains("Arroz", cut.Markup));
        cut.FindAll("button").First(b => b.TextContent.Contains("Arroz")).Click();

        Assert.False(closed);
    }
}
