using AngleSharp.Dom;
using ArggonStores.Shared.Billing;
using ArggonStores.Web.Pages.Marketplace;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class MarketplaceCreateStoreDataTransferConsentTest : BunitContext
{
    private const string Subdomain = "mi-tienda";
    private const string Checkbox = "[data-testid='data-transfer-consent']";

    private readonly Mock<IStoreCrudService> _storeService = new();
    private readonly Mock<ISubscriptionBillingClient> _billing = new();

    public MarketplaceCreateStoreDataTransferConsentTest()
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
        _storeService
            .Setup(s => s.RegisterStoreAsync(It.IsAny<CreateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RegisterStoreResponseDto { StoreId = Guid.NewGuid(), UserId = Guid.NewGuid() });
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
        Services.AddSingleton(_storeService.Object);
        Services.AddSingleton<IMarketplaceClientService>(Mock.Of<IMarketplaceClientService>());
        Services.AddSingleton(_billing.Object);
    }

    private void UseConsent(IInternationalTransferConsent consent) => Services.AddSingleton(consent);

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
        cut.FindComponents<Input>()
            .First(c => c.Instance.Label == label)
            .Find("input")
            .Input(value);

    private static void AdvanceToConfirmStep(IRenderedComponent<CreateStore> cut)
    {
        cut.Find("button").Click();
        cut.WaitForAssertion(() => Assert.Contains("Tu banda", cut.Markup));
        var buttons = cut.FindAll("button").ToList();
        buttons.Last(b => b.TextContent.Contains("Continuar", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => Assert.Contains("Confirmación", cut.Markup));
        cut.WaitForAssertion(() => Assert.Contains("Versión del 28/10/2026 (borrador)", cut.Markup));
    }

    private static void TickEveryOtherCheckbox(IRenderedComponent<CreateStore> cut)
    {
        for (var i = 0; i < cut.FindAll("input[type=checkbox]").Count; i++)
        {
            var checkbox = cut.FindAll("input[type=checkbox]")[i];
            if (checkbox.GetAttribute("data-testid") is null)
                checkbox.Change(true);
        }
    }

    private static IElement SubmitButton(IRenderedComponent<CreateStore> cut) =>
        cut.FindAll("button").First(b => b.TextContent.Contains("Empezar mi prueba", StringComparison.Ordinal));

    private CreateStoreDto? SubmittedRequest() =>
        _storeService.Invocations
            .Where(i => i.Method.Name == nameof(IStoreCrudService.RegisterStoreAsync))
            .Select(i => (CreateStoreDto)i.Arguments[0]!)
            .SingleOrDefault();

    [Fact]
    public void Step1_WhenTheConsentIsOn_ShowsNoCheckbox()
    {
        UseConsent(TestDataTransferConsent.Enabled());

        var cut = Render<CreateStore>();

        cut.WaitForAssertion(() => Assert.Contains("Información de la tienda", cut.Markup));
        Assert.Empty(cut.FindAll(Checkbox));
        Assert.Empty(cut.FindAll("a[href='/privacy']"));
    }

    [Fact]
    public void ConfirmStep_WhenTheConsentIsOn_ShowsTheUntickedConsentUnderTheTermsAndDpaBoxes()
    {
        UseConsent(TestDataTransferConsent.Enabled());

        var cut = RenderAndFillStep1();
        AdvanceToConfirmStep(cut);

        var checkbox = cut.Find(Checkbox);
        Assert.False(checkbox.HasAttribute("checked"));
        Assert.Equal("true", checkbox.GetAttribute("aria-required"));
        var consentLabel = checkbox.Closest("label")!;
        Assert.Equal(TestDataTransferConsent.ShownText, consentLabel.TextContent.Trim());
        Assert.Single(consentLabel.QuerySelectorAll("a[href='/privacy']"));
        Assert.Equal("_blank", consentLabel.QuerySelector("a")!.GetAttribute("target"));
        Assert.Equal("noopener", consentLabel.QuerySelector("a")!.GetAttribute("rel"));
        var labels = cut.FindAll("label").Where(l => l.QuerySelector("input[type=checkbox]") is not null).ToList();
        Assert.Equal(4, labels.Count);
        Assert.Contains("Acuerdo con el Comercio", labels[0].TextContent);
        Assert.Contains("Anexo A", labels[1].TextContent);
        Assert.Same(consentLabel, labels[2]);
        Assert.Contains("Entiendo cómo termina la prueba", labels[3].TextContent);
        Assert.True(SubmitButton(cut).HasAttribute("disabled"));
    }

    [Fact]
    public void Submit_WithEveryOtherBoxTicked_ButNotTheConsent_StaysDisabled_AndRegistersNothing()
    {
        UseConsent(TestDataTransferConsent.Enabled());

        var cut = RenderAndFillStep1();
        AdvanceToConfirmStep(cut);
        TickEveryOtherCheckbox(cut);

        cut.WaitForAssertion(() => Assert.True(SubmitButton(cut).HasAttribute("disabled")));
        SubmitButton(cut).Click();

        Assert.Null(SubmittedRequest());
        _storeService.Verify(
            s => s.RegisterStoreAsync(It.IsAny<CreateStoreDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void TickingTheConsentLast_EnablesTheSubmit_AndSendsThePublishedVersion()
    {
        UseConsent(TestDataTransferConsent.Enabled(textVersion: "2027-02-03"));

        var cut = RenderAndFillStep1();
        AdvanceToConfirmStep(cut);
        TickEveryOtherCheckbox(cut);
        cut.Find(Checkbox).Change(true);
        cut.WaitForAssertion(() => Assert.False(SubmitButton(cut).HasAttribute("disabled")));

        SubmitButton(cut).Click();

        cut.WaitForAssertion(() => Assert.NotNull(SubmittedRequest()));
        var request = SubmittedRequest()!;
        Assert.Equal("2027-02-03", request.DataTransferConsentVersion);
        Assert.True(request.AcceptTerms);
        Assert.True(request.AcceptDpa);
        Assert.Equal(Subdomain, request.Subdomain);
    }

    [Fact]
    public void UntickingTheConsent_DisablesTheSubmitAgain()
    {
        UseConsent(TestDataTransferConsent.Enabled());

        var cut = RenderAndFillStep1();
        AdvanceToConfirmStep(cut);
        TickEveryOtherCheckbox(cut);
        cut.Find(Checkbox).Change(true);
        cut.WaitForAssertion(() => Assert.False(SubmitButton(cut).HasAttribute("disabled")));

        cut.Find(Checkbox).Change(false);

        cut.WaitForAssertion(() => Assert.True(SubmitButton(cut).HasAttribute("disabled")));
    }

    [Fact]
    public void WhenTheConsentIsOff_ThereIsNoCheckbox_AndTheRegistrationSendsNoVersion()
    {
        UseConsent(TestDataTransferConsent.Disabled);

        var cut = RenderAndFillStep1();
        AdvanceToConfirmStep(cut);
        Assert.Empty(cut.FindAll(Checkbox));
        Assert.Empty(cut.FindAll("a[href='/privacy']"));
        for (var i = 0; i < cut.FindAll("input[type=checkbox]").Count; i++)
            cut.FindAll("input[type=checkbox]")[i].Change(true);
        cut.WaitForAssertion(() => Assert.False(SubmitButton(cut).HasAttribute("disabled")));

        SubmitButton(cut).Click();

        cut.WaitForAssertion(() => Assert.NotNull(SubmittedRequest()));
        Assert.Null(SubmittedRequest()!.DataTransferConsentVersion);
    }
}
