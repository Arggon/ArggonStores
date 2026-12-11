using ArggonStores.Shared.Store;
using ArggonStores.Web.Models;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Pages;

public class StoreDetailsPageTest : BunitContext
{
    private static readonly Guid StoreId = Guid.Parse("BBBB0001-0000-4000-8000-000000000001");

    private readonly Mock<IAuthState> _authState = new();
    private readonly Mock<IStoreCrudService> _storeCrud = new();
    private readonly Mock<IStoreAccessState> _storeAccess = new();

    public StoreDetailsPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _authState.SetupGet(a => a.StoreId).Returns(StoreId.ToString());
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(true);
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_storeCrud.Object);
        Services.AddSingleton(_storeAccess.Object);
    }

    private static StoreDto SampleStore(string? footerMessage = "Gracias por su compra") => new()
    {
        Id = StoreId,
        Name = "Tienda Central",
        Address = "Av. Siempreviva 742",
        Subdomain = "tienda-central",
        Email = "hola@tiendacentral.test",
        Cuit = "20123456786",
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
    public void SaveButton_Hidden_WhenCatalogMutateDenied()
    {
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(false);

        var cut = RenderWithStore();

        Assert.Empty(cut.FindAll("[data-testid='store-details-save']"));
        Assert.DoesNotContain("Guardar", cut.Markup);
        Assert.Contains("Av. Siempreviva 742", cut.Markup);

        Assert.True(cut.Find("#store-cuit").HasAttribute("disabled"));
        Assert.True(cut.Find("#store-footer-message").HasAttribute("disabled"));
        Assert.True(cut.Find("#store-iva-condition").HasAttribute("disabled"));
        Assert.Single(cut.FindAll("[data-testid='store-details-readonly-note']"));
        Assert.Contains("Solo lectura", cut.Find("[data-testid='store-details-readonly-note']").TextContent);
        Assert.Contains("Datos generales de tu tienda", cut.Markup);
        Assert.DoesNotContain("Editá los datos generales", cut.Markup);
    }

    [Fact]
    public void Form_RendersPreFilled_WithVisibleLabels()
    {
        var cut = RenderWithStore();

        Assert.Contains("Mensaje del pie de página", cut.Markup);
        Assert.Contains("Gracias por su compra", cut.Markup);
        Assert.Contains("Nombre de la tienda", cut.Markup);
        Assert.Contains("Dirección", cut.Markup);
        Assert.Contains("Email de contacto", cut.Markup);
        Assert.Contains("Subdominio", cut.Markup);

        Assert.Equal("Tienda Central", cut.FindComponent<Input>().Instance.Value);
        Assert.Contains("Av. Siempreviva 742", cut.Markup);
        Assert.Contains("tienda-central", cut.Markup);
        Assert.Contains("21/500", cut.Markup);
    }

    [Fact]
    public void RequiredFields_AreVisiblyMarked_AndContactFieldsAreNotForced()
    {
        var cut = RenderWithStore();

        Assert.Equal(2, cut.FindAll("input[aria-required='true']").Count);
        Assert.Contains("Campo obligatorio.", cut.Markup);
        Assert.Contains("Dirección", cut.Markup);
    }

    [Fact]
    public void SellerDataWarning_Hidden_WhenTheIdentityDataIsComplete()
    {
        var cut = RenderWithStore();

        Assert.Empty(cut.FindAll("[data-testid='store-seller-data-warning']"));
    }

    [Fact]
    public void SellerDataWarning_ListsEveryMissingField_WhenTheIdentityDataIsIncomplete()
    {
        var cut = RenderWithStore(SampleStore() with { Cuit = null, Email = null, Address = "" });

        var warning = cut.Find("[data-testid='store-seller-data-warning']");
        Assert.Contains("Res. SC 270/2020", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("CUIT", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("Domicilio", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("Correo de contacto", warning.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_SendsTheContactEmail()
    {
        _storeCrud
            .Setup(s => s.UpdateStoreAsync(StoreId, It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SampleStore() with { Email = "ventas@tiendacentral.test" });

        var cut = RenderWithStore();

        cut.Find("#store-email").Input("ventas@tiendacentral.test");
        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => Assert.Contains("Detalles de la tienda guardados", cut.Markup));
        _storeCrud.Verify(s => s.UpdateStoreAsync(
            StoreId,
            It.Is<UpdateStoreDto>(r => r.Email == "ventas@tiendacentral.test"),
            It.IsAny<CancellationToken>()), Times.Once);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Save_ClearingTheContactEmail_IsSentAsEmpty()
    {
        _storeCrud
            .Setup(s => s.UpdateStoreAsync(StoreId, It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SampleStore() with { Email = "" });

        var cut = RenderWithStore();

        cut.Find("#store-email").Input("");
        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => Assert.Contains("Detalles de la tienda guardados", cut.Markup));
        _storeCrud.Verify(s => s.UpdateStoreAsync(
            StoreId,
            It.Is<UpdateStoreDto>(r => r.Email == ""),
            It.IsAny<CancellationToken>()), Times.Once);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task FreshStore_WithEmptyAddress_SavesFooterMessageWithoutAddress()
    {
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

    [Theory]
    [InlineData("ab", "El subdominio tiene que tener al menos 3 caracteres. Probá con un nombre más largo.")]
    [InlineData("Admin", "Ese subdominio está reservado. Elegí otro.")]
    [InlineData("mi_tienda", "El subdominio solo puede tener letras minúsculas, números y guiones, sin empezar ni terminar con guion ni tener dos guiones seguidos.")]
    public void ClientValidation_ChangedSubdomain_ShowsSharedVoseoMessage(string value, string expected)
    {
        var cut = RenderWithStore();

        cut.FindComponents<Input>()
            .First(c => c.Instance.Label == "Subdominio")
            .Find("input")
            .Change(value);

        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        Assert.Contains(expected, cut.Markup);
        Assert.Equal(expected, StoreSubdomain.Validate(StoreSubdomain.Normalize(value)));
        _storeCrud.Verify(s => s.UpdateStoreAsync(It.IsAny<Guid>(), It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void ClientValidation_AllowsEmptyAddress()
    {
        var updated = SampleStore() with { FooterMessage = "Mensaje" };
        _storeCrud
            .Setup(s => s.UpdateStoreAsync(StoreId, It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(updated);

        var cut = RenderWithStore();

        cut.FindComponents<Input>()
            .First(c => c.Instance.Label == "Dirección")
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
        var cut = RenderWithStore();

        var h1 = cut.Find("h1");
        Assert.Equal("Detalles de la tienda", h1.TextContent.Trim());

        var titleBlock = h1.ParentElement;
        Assert.Equal(2, titleBlock.Children.Length);
        Assert.Equal("h1", titleBlock.Children[0].LocalName);
        Assert.Equal("p", titleBlock.Children[1].LocalName);

        var headerRow = titleBlock.ParentElement;
        Assert.Single(headerRow.Children);
    }

    [Fact]
    public void FooterTextarea_DeclaresVerticalResize_AndKeepsRowsMaxlengthContract()
    {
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
    [Fact]
    public void FiscalData_HasReceptorHint_LinkingToMiSuscripcion()
    {
        var cut = RenderWithStore();

        var hint = cut.Find("#store-fiscal-data [data-testid='store-fiscal-receptor-hint']");
        Assert.Contains("Estos datos son para el ticket. Los datos para la factura de tu suscripción se cargan en Mi suscripción.", hint.TextContent);
        var link = hint.QuerySelector("a")!;
        Assert.Equal("/inventory/subscription#receptor-billing", link.GetAttribute("href"));
        Assert.Equal("Mi suscripción", link.TextContent.Trim());
    }
}
