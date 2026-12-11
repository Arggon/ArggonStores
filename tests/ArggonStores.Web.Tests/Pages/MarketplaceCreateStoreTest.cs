using ArggonStores.Web.Pages.Marketplace;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Billing;
using ArggonStores.Shared.Store;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class MarketplaceCreateStoreTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStoreCrudService> _storeService = new();
    private readonly Mock<ISubscriptionBillingClient> _billing = new();

    public MarketplaceCreateStoreTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _storeService.Setup(s => s.GetAgreementVersionsAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MerchantAgreementCurrentVersionsDto
            {
                TermsVersion = "2026-10-28-draft-744",
                DpaVersion = "2026-10-28-draft-744",
                Locale = "es-AR",
                TermsSha256 = "abc",
                DpaSha256 = "def",
                CheckboxLabelVersion = "2026-10-28-checkbox-v1",
                SelfSignupOpen = true,
            });
        Services.AddSingleton(_storeService.Object);
        Services.AddSingleton<IMarketplaceClientService>(Mock.Of<IMarketplaceClientService>());
        _billing.Setup(b => b.GetPublishedCatalogAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicBillingCatalogDto
            {
                SubscriptionsEnabled = true,
                SelfServiceCancelEnabled = false,
                Plans =
                [
                    new SubscriptionPlanDto
                    {
                        Code = "B0",
                        DisplayName = "Emprendedor",
                        AmountArs = 19999m,
                        VolumeMinArs = 0,
                        VolumeMaxArs = 1500001,
                        IsSelfServe = true,
                    },
                ],
            });
        Services.AddSingleton(_billing.Object);
        Services.AddSingleton(TestDataTransferConsent.Disabled);
    }

    private void SetupSuccessfulRegistration() =>
        _storeService
            .Setup(s => s.RegisterStoreAsync(It.IsAny<CreateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RegisterStoreResponseDto { StoreId = Guid.NewGuid(), UserId = Guid.NewGuid() });

    private IRenderedComponent<CreateStore> RenderAndFillStep1()
    {
        var cut = Render<CreateStore>();
        FillInput(cut, "Nombre de la tienda", "Mi Tienda");
        FillInput(cut, "Subdominio", Subdomain);
        FillInput(cut, "Dirección", "Calle Falsa 123");
        FillInput(cut, "CUIT", "20-12345678-6");
        FillInput(cut, "Email de contacto", "dueno@mitienda.test");
        FillInput(cut, "Usuario", "owner");
        FillInput(cut, "Contraseña", "Secreta123!");
        return cut;
    }

    private static void FillInput(IRenderedComponent<CreateStore> cut, string label, string value) =>
        cut.FindComponents<ArggonStores.Web.Components.UI.Input>()
            .First(c => c.Instance.Label == label)
            .Find("input")
            .Input(value);

    private void AdvanceToConfirm(IRenderedComponent<CreateStore> cut)
    {
        cut.Find("button").Click();
        cut.WaitForAssertion(() => Assert.Contains("Tu banda", cut.Markup));
        var buttons = cut.FindAll("button").ToList();
        buttons.Last(b => b.TextContent.Contains("Continuar", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => Assert.Contains("Confirmación", cut.Markup));
        cut.WaitForAssertion(() =>
            Assert.True(
                cut.Markup.Contains("Versión del 28/10/2026 (borrador)", StringComparison.Ordinal)
                || cut.Markup.Contains("Vigente desde 15/11/2026", StringComparison.Ordinal),
                "confirm step should show user-facing version labels"));
        Assert.DoesNotContain("2026-10-28-draft-744", cut.Markup);
        Assert.DoesNotContain("2026-11-15", cut.Markup);
        Assert.Contains(@"href=""/acuerdo""", cut.Markup);
        Assert.Contains(@"href=""/dpa""", cut.Markup);
        Assert.DoesNotContain(@"href=""/terms""", cut.Markup);
        Assert.DoesNotContain("#1009", cut.Markup);
        var n = cut.FindAll("input[type=checkbox]").Count;
        Assert.True(n >= 2, $"Expected AcceptTerms/AcceptDpa checkboxes, found {n}");
        for (var i = 0; i < n; i++)
            cut.FindAll("input[type=checkbox]")[i].Change(true);
    }


    private void SetupAgreementVersions(bool selfSignupOpen) =>
        _storeService.Setup(s => s.GetAgreementVersionsAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MerchantAgreementCurrentVersionsDto
            {
                TermsVersion = "2026-10-28-draft-744",
                DpaVersion = "2026-10-28-draft-744",
                Locale = "es-AR",
                TermsSha256 = "abc",
                DpaSha256 = "def",
                CheckboxLabelVersion = "2026-10-28-checkbox-v1",
                SelfSignupOpen = selfSignupOpen,
            });

    [Fact]
    public void Render_ShowsClosedNotice_AndNoForm_WhenServerReportsSelfSignupClosed()
    {
        SetupAgreementVersions(selfSignupOpen: false);

        var cut = Render<CreateStore>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=signup-closed]")));
        Assert.Equal("El alta de tiendas todavía no está abierta", cut.Find("h1").TextContent.Trim());
        Assert.Contains("break-words", cut.Find("h1").ClassList);
        Assert.DoesNotContain("anywhere", cut.Markup);
        Assert.Single(cut.FindAll("h1"));
        Assert.DoesNotContain("Creá tu tienda", cut.Markup);
        Assert.Contains(
            "El alta desde este formulario no está habilitada por ahora.",
            cut.Find("[data-testid=signup-closed]").TextContent);
        Assert.DoesNotContain("Hasta que", cut.Markup);
        Assert.DoesNotContain("borrador", cut.Markup);
        Assert.Contains("textos publicados", cut.Find("[data-testid=signup-closed]").TextContent);
        Assert.Contains(@"href=""/marketplace/planes""", cut.Markup);
        Assert.Contains(@"href=""/contact""", cut.Markup);
        Assert.Equal(3, cut.FindAll("[data-testid=signup-closed] a:not([target=_blank])").Count);
        Assert.Contains(@"href=""/acuerdo""", cut.Markup);
        Assert.Contains(@"href=""/dpa""", cut.Markup);
        foreach (var link in cut.FindAll("[data-testid=signup-closed] a[target=_blank]"))
            Assert.Contains("(se abre en otra pestaña)", link.QuerySelector(".sr-only")?.TextContent);
        Assert.Equal(2, cut.FindAll("[data-testid=signup-closed] a[target=_blank]").Count);
        Assert.Empty(cut.FindAll("input"));
        Assert.Empty(cut.FindAll("button"));
        Assert.DoesNotContain("Información de la tienda", cut.Markup);
        _storeService.Verify(
            s => s.RegisterStoreAsync(It.IsAny<CreateStoreDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void Render_ShowsClosedNotice_WhenServerOmitsSelfSignupOpen()
    {
        _storeService.Setup(s => s.GetAgreementVersionsAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MerchantAgreementCurrentVersionsDto { TermsVersion = "t", DpaVersion = "d" });

        var cut = Render<CreateStore>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=signup-closed]")));
    }

    [Fact]
    public void Render_KeepsForm_WhenAgreementVersionsCannotLoad()
    {
        _storeService.Setup(s => s.GetAgreementVersionsAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("offline"));

        var cut = Render<CreateStore>();

        Assert.Empty(cut.FindAll("[data-testid=signup-closed]"));
        Assert.Empty(cut.FindAll("[data-testid=signup-gate-loading]"));
        Assert.Contains("Información de la tienda", cut.Markup);
    }

    [Fact]
    public void Render_KeepsForm_WhenAgreementVersionsTimesOut()
    {
        _storeService.Setup(s => s.GetAgreementVersionsAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TaskCanceledException());

        var cut = Render<CreateStore>();

        Assert.Empty(cut.FindAll("[data-testid=signup-closed]"));
        Assert.Empty(cut.FindAll("[data-testid=signup-gate-loading]"));
        Assert.Contains("Información de la tienda", cut.Markup);
    }

    [Fact]
    public void Submit_SwitchesToClosedNotice_WhenRegisterReturnsSelfSignupClosed()
    {
        _storeService
            .Setup(s => s.RegisterStoreAsync(It.IsAny<CreateStoreDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArggonStores.Web.Models.ApiException(
                400,
                $$"""{"type":"about:blank","title":"Bad Request","status":400,"detail":"cerrado","code":"{{MerchantAgreementErrorCodes.SelfSignupClosed}}"}""",
                "Bad Request"));
        var cut = RenderAndFillStep1();
        AdvanceToConfirm(cut);

        cut.FindAll("button").First(b => b.TextContent.Contains("Empezar mi prueba", StringComparison.Ordinal)).Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=signup-closed]")));
        Assert.DoesNotContain("cerrado", cut.Find("[data-testid=signup-closed]").TextContent);
        var h1 = cut.Find("h1");
        Assert.Equal("-1", h1.GetAttribute("tabindex"));
        cut.WaitForAssertion(() => JSInterop.VerifyFocusAsyncInvoke());
    }

    [Fact]
    public void Render_ShowsLoadingLine_UntilGateStatusLoads_ThenTheForm()
    {
        var pending = new TaskCompletionSource<MerchantAgreementCurrentVersionsDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        _storeService.Setup(s => s.GetAgreementVersionsAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(pending.Task);

        var cut = Render<CreateStore>();

        Assert.NotNull(cut.Find("[data-testid=signup-gate-loading]"));
        Assert.Empty(cut.FindAll("input"));
        Assert.Empty(cut.FindAll("[data-testid=signup-closed]"));
        Assert.DoesNotContain("Información de la tienda", cut.Markup);

        pending.SetResult(new MerchantAgreementCurrentVersionsDto { TermsVersion = "t", DpaVersion = "d", SelfSignupOpen = true });

        cut.WaitForAssertion(() => Assert.Contains("Información de la tienda", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid=signup-gate-loading]"));
    }

    [Fact]
    public void Render_ShowsLoadingLine_ThenClosedNotice_WhenGateClosed()
    {
        var pending = new TaskCompletionSource<MerchantAgreementCurrentVersionsDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        _storeService.Setup(s => s.GetAgreementVersionsAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(pending.Task);

        var cut = Render<CreateStore>();
        Assert.NotNull(cut.Find("[data-testid=signup-gate-loading]"));
        Assert.Empty(cut.FindAll("input"));

        pending.SetResult(new MerchantAgreementCurrentVersionsDto { TermsVersion = "t", DpaVersion = "d", SelfSignupOpen = false });

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=signup-closed]")));
        Assert.Empty(cut.FindAll("input"));
        Assert.Empty(cut.FindAll("[data-testid=signup-gate-loading]"));
    }

    [Fact]
    public void Render_ShowsFormHeadingsAndContinueButton()
    {
        var cut = Render<CreateStore>();

        Assert.Contains("Creá tu tienda", cut.Markup);
        Assert.Contains("Información de la tienda", cut.Markup);
        Assert.Contains("Cuenta de administrador", cut.Markup);
        Assert.Contains("Continuar", cut.Find("button").TextContent);
        Assert.False(cut.Find("button").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Submit_DisabledWhileLoading_ThroughButtonOnClickGuard()
    {
        var gate = new TaskCompletionSource<RegisterStoreResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        _storeService
            .Setup(s => s.RegisterStoreAsync(It.IsAny<CreateStoreDto>(), It.IsAny<CancellationToken>()))
            .Returns(gate.Task);

        var cut = RenderAndFillStep1();
        AdvanceToConfirm(cut);

        var submit = cut.FindAll("button").First(b => b.TextContent.Contains("Empezar mi prueba", StringComparison.Ordinal));
        await cut.InvokeAsync(() => submit.Click());

        submit = cut.FindAll("button").First(b => b.TextContent.Contains("Empezar mi prueba", StringComparison.Ordinal) || b.HasAttribute("disabled"));
        Assert.True(submit.HasAttribute("disabled"), "submit button must be disabled while isLoading");
        _storeService.Verify(
            s => s.RegisterStoreAsync(It.IsAny<CreateStoreDto>(), It.IsAny<CancellationToken>()),
            Times.Once);

        gate.SetResult(new RegisterStoreResponseDto { StoreId = Guid.NewGuid(), UserId = Guid.NewGuid() });
        cut.WaitForAssertion(() =>
        {
            var btn = cut.FindAll("button").FirstOrDefault(b => b.TextContent.Contains("Empezar mi prueba", StringComparison.Ordinal));
            Assert.NotNull(btn);
            Assert.False(btn!.HasAttribute("disabled"));
        });
    }

    [Fact]
    public void Submit_RegistersStore_AndNavigatesToStorefront()
    {
        SetupSuccessfulRegistration();
        var cut = RenderAndFillStep1();
        AdvanceToConfirm(cut);
        var navigation = Services.GetRequiredService<NavigationManager>();

        cut.FindAll("button").First(b => b.TextContent.Contains("Empezar mi prueba", StringComparison.Ordinal)).Click();

        cut.WaitForAssertion(() =>
            Assert.EndsWith(AppRoutes.MarketplaceStore(Subdomain), navigation.Uri));
        _storeService.Verify(
            s => s.RegisterStoreAsync(
                It.Is<CreateStoreDto>(d =>
                    d.Subdomain == Subdomain
                    && d.AcceptTerms
                    && d.AcceptDpa
                    && d.Locale == "es-AR"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void Step1_MissingSellerData_BlocksAndListsWhatIsMissing()
    {
        var cut = Render<CreateStore>();
        FillInput(cut, "Nombre de la tienda", "Mi Tienda");
        FillInput(cut, "Subdominio", Subdomain);
        FillInput(cut, "Usuario", "owner");
        FillInput(cut, "Contraseña", "Secreta123!");

        cut.Find("button").Click();

        Assert.Contains("Res. SC 270/2020", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("domicilio", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("correo de contacto", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("CUIT", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Tu banda", cut.Markup);
        _storeService.Verify(
            s => s.RegisterStoreAsync(It.IsAny<CreateStoreDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void Step1_SendsTheSellerIdentityDataWithTheRegistration()
    {
        SetupSuccessfulRegistration();
        var cut = RenderAndFillStep1();
        AdvanceToConfirm(cut);

        cut.FindAll("button").First(b => b.TextContent.Contains("Empezar mi prueba", StringComparison.Ordinal)).Click();

        cut.WaitForAssertion(() =>
            Assert.EndsWith(AppRoutes.MarketplaceStore(Subdomain), Services.GetRequiredService<NavigationManager>().Uri));
        _storeService.Verify(
            s => s.RegisterStoreAsync(
                It.Is<CreateStoreDto>(d => d.Cuit == "20-12345678-6" && d.Email == "dueno@mitienda.test"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void ConfirmStep_ShowsUserFacingVersionLabels_NotRawIds_ForDraft()
    {
        var cut = RenderAndFillStep1();
        AdvanceToConfirm(cut);

        Assert.Contains("Versión del 28/10/2026 (borrador)", cut.Markup);
        Assert.Equal(2, cut.Markup.Split("Versión del 28/10/2026 (borrador)").Length - 1);
        Assert.DoesNotContain("2026-10-28-draft-744", cut.Markup);
        Assert.DoesNotContain("versión 2026", cut.Markup);
    }

    [Fact]
    public void ConfirmStep_ShowsVigenteDesde_WhenVersionsAreFinal()
    {
        _storeService.Setup(s => s.GetAgreementVersionsAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MerchantAgreementCurrentVersionsDto
            {
                TermsVersion = "2026-11-15",
                DpaVersion = "2026-11-15",
                Locale = "es-AR",
                TermsSha256 = "abc",
                DpaSha256 = "def",
                CheckboxLabelVersion = "2026-10-28-checkbox-v1",
                SelfSignupOpen = true,
            });

        var cut = RenderAndFillStep1();
        AdvanceToConfirm(cut);

        Assert.Contains("Vigente desde 15/11/2026", cut.Markup);
        Assert.Equal(2, cut.Markup.Split("Vigente desde 15/11/2026").Length - 1);
        Assert.DoesNotContain("2026-11-15", cut.Markup);
        Assert.DoesNotContain("(borrador)", cut.Markup);
    }


    private const string TrialBlurbCancelOn =
        "Empezás una prueba de 3 meses sin tarjeta. Al terminar te pedimos Mercado Pago para el fee de tu banda. No hay cobro automático sin tu consentimiento. Podés darte de baja cuando quieras.";

    private const string TrialBlurbCancelOff =
        "Empezás una prueba de 3 meses sin tarjeta. Al terminar te pedimos Mercado Pago para el fee de tu banda. No hay cobro automático sin tu consentimiento. Cómo cancelar está en los Términos.";

    [Fact]
    public void ConfirmStep_TrialBlurbAndConsent_PointToTerms_WhenSelfServiceCancelOff()
    {
        var cut = RenderAndFillStep1();
        AdvanceToConfirm(cut);
        cut.WaitForAssertion(() => Assert.Contains(TrialBlurbCancelOff, cut.Markup));
        Assert.DoesNotContain("Podés darte de baja cuando quieras.", cut.Markup);
        Assert.Contains("según los Términos", cut.Markup);
        Assert.DoesNotContain("cancelar con el BOTÓN DE BAJA DE SERVICIO", cut.Markup);
        Assert.DoesNotContain("BOTÓN DE BAJA DE SERVICIO", cut.Markup);
    }

    [Fact]
    public void ConfirmStep_TrialBlurbAndConsent_MentionBaja_WhenSelfServiceCancelOn()
    {
        _billing.Setup(b => b.GetPublishedCatalogAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicBillingCatalogDto
            {
                SubscriptionsEnabled = true,
                SelfServiceCancelEnabled = true,
                Plans =
                [
                    new SubscriptionPlanDto
                    {
                        Code = "B0",
                        DisplayName = "Emprendedor",
                        AmountArs = 19999m,
                        VolumeMinArs = 0,
                        VolumeMaxArs = 1500001,
                        IsSelfServe = true,
                    },
                ],
            });
        var cut = RenderAndFillStep1();
        AdvanceToConfirm(cut);
        cut.WaitForAssertion(() => Assert.Contains(TrialBlurbCancelOn, cut.Markup));
        Assert.DoesNotContain("Cómo cancelar está en los Términos.", cut.Markup);
        Assert.Contains("BOTÓN DE BAJA DE SERVICIO", cut.Markup);
        Assert.Contains("cancelar con el BOTÓN DE BAJA DE SERVICIO", cut.Markup);
        Assert.DoesNotContain("según los Términos", cut.Markup);
    }

}
