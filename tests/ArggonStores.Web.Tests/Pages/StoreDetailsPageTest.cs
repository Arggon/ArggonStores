using ArggonStores.Shared.Store;
using ArggonStores.Web.Models;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// bUnit tests for the admin store-details edit form (task
/// task-add-admin-ui-for-editing-store-details-footermessage): pre-filled fields
/// with visible labels, PUT payload via UpdateStoreAsync, server validation errors
/// rendered on the matching field, success toast + form refresh.
/// </summary>
public class StoreDetailsPageTest : BunitContext
{
    private static readonly Guid StoreId = Guid.Parse("BBBB0001-0000-4000-8000-000000000001");

    private readonly Mock<IAuthState> _authState = new();
    private readonly Mock<IStoreCrudService> _storeCrud = new();

    public StoreDetailsPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _authState.SetupGet(a => a.StoreId).Returns(StoreId.ToString());
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_storeCrud.Object);
    }

    private static StoreDto SampleStore(string? footerMessage = "Gracias por su compra") => new()
    {
        Id = StoreId,
        Name = "Tienda Central",
        Address = "Av. Siempreviva 742",
        Subdomain = "tienda-central",
        FooterMessage = footerMessage,
        IsActive = true
    };

    private void SetupGetStore(StoreDto store) => _storeCrud
        .Setup(s => s.GetStoreAsync(StoreId, It.IsAny<CancellationToken>()))
        .ReturnsAsync(new QueryResult<StoreDto>(store, isLoading: false, isError: false, error: null, isStale: false));

    private IRenderedComponent<StoreDetails> RenderWithStore(StoreDto? store = null)
    {
        SetupGetStore(store ?? SampleStore());
        var cut = Render<StoreDetails>();
        cut.WaitForAssertion(() => Assert.Contains("Tienda Central", cut.Markup));
        return cut;
    }

    [Fact]
    public void Form_RendersPreFilled_WithVisibleLabels()
    {
        var cut = RenderWithStore();

        Assert.Contains("Mensaje del pie de página", cut.Markup);
        Assert.Contains("Gracias por su compra", cut.Markup);
        Assert.Contains("Nombre de la tienda", cut.Markup);
        Assert.Contains("Dirección (opcional)", cut.Markup);
        Assert.Contains("Subdominio", cut.Markup);

        Assert.Equal("Tienda Central", cut.FindComponent<Input>().Instance.Value);
        Assert.Contains("Av. Siempreviva 742", cut.Markup);
        Assert.Contains("tienda-central", cut.Markup);
        Assert.Contains("21/500", cut.Markup);
    }

    [Fact]
    public void RequiredFields_AreVisiblyMarked_AndAddressIsOptional()
    {
        var cut = RenderWithStore();

        // Name + subdomain are the required fields (aria markers + asterisk legend);
        // the address is explicitly optional so a fresh store can be saved.
        Assert.Equal(2, cut.FindAll("input[aria-required='true']").Count);
        Assert.Contains("Campo obligatorio.", cut.Markup);
        Assert.Contains("Dirección (opcional)", cut.Markup);
    }

    [Fact]
    public async Task FreshStore_WithEmptyAddress_SavesFooterMessageWithoutAddress()
    {
        // Fresh store as provisioned by the seeder: empty address, must still be
        // savable (bug bug-store-details-fresh-store-cannot-save).
        _storeCrud
            .Setup(s => s.UpdateStoreAsync(StoreId, It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SampleStore() with { Address = "", FooterMessage = "Bienvenido a la tienda" });

        var cut = RenderWithStore(SampleStore(footerMessage: null) with { Address = "" });

        cut.Find("#store-footer-message").Input("Bienvenido a la tienda");
        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => Assert.Contains("Detalles de la tienda guardados", cut.Markup));
        _storeCrud.Verify(s => s.UpdateStoreAsync(
            StoreId,
            It.Is<UpdateStoreDto>(r => r.Address == "" && r.FooterMessage == "Bienvenido a la tienda"),
            It.IsAny<CancellationToken>()), Times.Once);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Submit_CallsUpdateStoreAsync_WithTrimmedPayload()
    {
        var updated = SampleStore() with { FooterMessage = "Nuevo mensaje" };
        _storeCrud
            .Setup(s => s.UpdateStoreAsync(StoreId, It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(updated);

        var cut = RenderWithStore();

        var footer = cut.Find("#store-footer-message");
        footer.Input("  Nuevo mensaje  ");

        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => Assert.Contains("Detalles de la tienda guardados", cut.Markup));

        _storeCrud.Verify(s => s.UpdateStoreAsync(
            StoreId,
            It.Is<UpdateStoreDto>(r =>
                r.Name == "Tienda Central" &&
                r.Address == "Av. Siempreviva 742" &&
                r.Subdomain == "tienda-central" &&
                r.FooterMessage == "  Nuevo mensaje  "),
            It.IsAny<CancellationToken>()), Times.Once);
        await Task.CompletedTask;
    }

    [Fact]
    public void ServerValidationError_OnFooter_RendersOnField()
    {
        _storeCrud
            .Setup(s => s.UpdateStoreAsync(StoreId, It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()))
            .Throws(new ApiException(400,
                """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"Validation","errors":{"footerMessage":["Store footer message must be at most 500 characters long."]}}""",
                "Validation failed"));

        var cut = RenderWithStore();

        cut.Find("#store-footer-message").Input(new string('x', 480));
        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => Assert.Contains("must be at most 500 characters", cut.Markup));
    }

    [Fact]
    public void ClientValidation_BlocksSubmit_WhenRequiredFieldsEmpty()
    {
        var cut = RenderWithStore();

        var nameInput = cut.FindAll("input").First(i => i.GetAttribute("type") == "text");
        nameInput.Change(string.Empty);

        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        Assert.Contains("El nombre de la tienda es obligatorio.", cut.Markup);
        _storeCrud.Verify(s => s.UpdateStoreAsync(It.IsAny<Guid>(), It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void ClientValidation_BlocksSubmit_WhenSubdomainEmpty()
    {
        var cut = RenderWithStore();

        cut.FindComponents<Input>()
            .First(c => c.Instance.Label == "Subdominio")
            .Find("input")
            .Change(string.Empty);

        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        Assert.Contains("El subdominio es obligatorio.", cut.Markup);
        _storeCrud.Verify(s => s.UpdateStoreAsync(It.IsAny<Guid>(), It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void ClientValidation_AllowsEmptyAddress()
    {
        // Address is optional per the chosen contract: clearing it must NOT block
        // the save (the API's PUT update keeps the stored value instead).
        var updated = SampleStore() with { FooterMessage = "Mensaje" };
        _storeCrud
            .Setup(s => s.UpdateStoreAsync(StoreId, It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(updated);

        var cut = RenderWithStore();

        cut.FindComponents<Input>()
            .First(c => c.Instance.Label == "Dirección (opcional)")
            .Find("input")
            .Change(string.Empty);

        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => Assert.Contains("Detalles de la tienda guardados", cut.Markup));
        Assert.DoesNotContain("La dirección es obligatoria.", cut.Markup);
        _storeCrud.Verify(s => s.UpdateStoreAsync(
            StoreId,
            It.Is<UpdateStoreDto>(r => r.Address == ""),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Success_RefreshesForm_FromUpdatedStore()
    {
        var updated = SampleStore() with { FooterMessage = "Mensaje actualizado", Address = "Nueva Dirección 1" };
        _storeCrud
            .Setup(s => s.UpdateStoreAsync(StoreId, It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(updated);

        var cut = RenderWithStore();

        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => Assert.Contains("Mensaje actualizado", cut.Markup));
        Assert.Contains("Nueva Dirección 1", cut.Markup);
        Assert.Contains("19/500", cut.Markup);
        await Task.CompletedTask;
    }

    [Fact]
    public void Header_RendersPlainTitleBlock_WithoutLeadingIcon()
    {
        // Site convention (Dashboard, Pedidos, Reportes, Historial de Ventas,
        // Clientes, Turnos de Caja): manager page headers are a plain
        // title + subtitle block — no material icon to the left of the <h1>
        // (bug-store-details-ui-inconsistencies).
        var cut = RenderWithStore();

        var h1 = cut.Find("h1");
        Assert.Equal("Detalles de la Tienda", h1.TextContent.Trim());

        // Neither inside the title block nor beside it: the pre-fix markup
        // parked the `store` icon as a sibling of the block's wrapper div.
        Assert.Empty(h1.ParentElement.QuerySelectorAll("span.material-symbols-outlined"));
        Assert.Empty(h1.ParentElement.ParentElement.QuerySelectorAll("span.material-symbols-outlined"));
    }

    [Fact]
    public void FooterTextarea_ResizeConstrainedToVertical_GridStaysIntact()
    {
        // The textarea spans both grid columns (md:col-span-2); the UA-default
        // resize: both let it be dragged wider than its cell, deforming the
        // md:grid-cols-2 layout. resize-y keeps vertical growth (usable for
        // the 500-char message) while horizontal drag — the layout-breaking
        // direction — is gone (bug-store-details-ui-inconsistencies).
        var cut = RenderWithStore();

        var textarea = cut.Find("#store-footer-message");
        Assert.Contains("resize-y", textarea.ClassName);
        Assert.Equal("3", textarea.GetAttribute("rows"));
        Assert.Equal("500", textarea.GetAttribute("maxlength"));
    }

    [Fact]
    public void LoadFailure_ShowsErrorState()
    {
        _storeCrud
            .Setup(s => s.GetStoreAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StoreDto>(null, isLoading: false, isError: true, error: "boom", isStale: false));

        var cut = Render<StoreDetails>();

        cut.WaitForAssertion(() => Assert.Contains("No se pudieron cargar los datos de la tienda.", cut.Markup));
        Assert.Contains("boom", cut.Markup);
    }

    [Fact]
    public void FiscalData_InvalidCuitCheckDigit_BlocksSave_WithFieldError()
    {
        var cut = RenderWithStore();

        cut.Find("#store-cuit").Input("20-12345678-7");
        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => Assert.Contains("dígito verificador", cut.Markup));
        _storeCrud.Verify(s => s.UpdateStoreAsync(It.IsAny<Guid>(), It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void FiscalData_ValidValues_AreSentNormalized()
    {
        _storeCrud
            .Setup(s => s.UpdateStoreAsync(StoreId, It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SampleStore() with { Cuit = "20123456786" });
        var cut = RenderWithStore();

        cut.Find("#store-cuit").Input("20-12345678-6");
        cut.Find("#store-legal-name").Input("Almacén SRL");
        cut.Find("#store-iva-condition").Change("Monotributo");
        cut.Find("#store-activity-start").Input("2020-03-01");
        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => Assert.Contains("Detalles de la tienda guardados", cut.Markup));
        _storeCrud.Verify(s => s.UpdateStoreAsync(
            StoreId,
            It.Is<UpdateStoreDto>(r =>
                r.Cuit == "20123456786" &&
                r.LegalName == "Almacén SRL" &&
                r.IvaCondition == "Monotributo" &&
                r.ActivityStartDate == new DateOnly(2020, 3, 1) &&
                !r.ClearActivityStartDate),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
