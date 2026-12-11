using ArggonStores.Web.Pages.Account;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class AccountRegisterDataTransferConsentTest : BunitContext
{
    private const string Checkbox = "[data-testid='data-transfer-consent']";

    private readonly Mock<ICustomerSessionState> _customerSession = new();
    private readonly Mock<ICustomerAccountClient> _accountClient = new();

    public AccountRegisterDataTransferConsentTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _customerSession.Setup(s => s.GetAntiforgeryTokenAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync("csrf-token");

        Services.AddSingleton(_customerSession.Object);
        Services.AddSingleton(_accountClient.Object);
    }

    private void UseConsent(IInternationalTransferConsent consent) => Services.AddSingleton(consent);

    private void AcceptRegistration() =>
        _accountClient
            .Setup(c => c.RegisterAsync(It.IsAny<CustomerRegisterRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CustomerAuthResponse
            {
                AccessToken = "new-access-token",
                Customer = new CustomerDto { Id = Guid.NewGuid(), Email = "shopper@test.com", FullName = "Shopper Test" }
            });

    private static void FillValidForm(IRenderedComponent<AccountRegister> cut)
    {
        cut.Find("[data-testid='account-register-name']").Input("Shopper Test");
        cut.Find("[data-testid='account-register-email']").Input("shopper@test.com");
        cut.Find("[data-testid='account-register-password']").Input("Passw0rd1");
        cut.Find("[data-testid='account-register-password-confirm']").Input("Passw0rd1");
    }

    private CustomerRegisterRequest? SubmittedRequest() =>
        _accountClient.Invocations
            .Where(i => i.Method.Name == nameof(ICustomerAccountClient.RegisterAsync))
            .Select(i => (CustomerRegisterRequest)i.Arguments[0]!)
            .SingleOrDefault();

    [Fact]
    public void Render_WhenTheConsentIsOn_ShowsTheUntickedCheckboxWithThePublishedText()
    {
        UseConsent(TestDataTransferConsent.Enabled());

        var cut = Render<AccountRegister>();

        var checkbox = cut.Find(Checkbox);
        Assert.False(checkbox.HasAttribute("checked"));
        Assert.Equal("true", checkbox.GetAttribute("aria-required"));
        Assert.Equal(TestDataTransferConsent.ShownText, checkbox.Closest("label")!.TextContent.Trim());
        Assert.Single(checkbox.Closest("label")!.QuerySelectorAll("a[href='/privacy']"));
        Assert.Empty(cut.FindAll("[data-testid='account-register-error']"));
    }

    [Fact]
    public void Render_WhenTheConsentIsOff_ShowsNoCheckbox_AndSendsNoVersion()
    {
        UseConsent(TestDataTransferConsent.Disabled);
        AcceptRegistration();

        var cut = Render<AccountRegister>();

        Assert.Empty(cut.FindAll(Checkbox));
        FillValidForm(cut);
        cut.Find("[data-testid='account-register-submit']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(SubmittedRequest()));
        Assert.Null(SubmittedRequest()!.DataTransferConsentVersion);
    }

    [Fact]
    public void Submit_WithoutTicking_ShowsTheError_AndDoesNotCallTheApi()
    {
        UseConsent(TestDataTransferConsent.Enabled());

        var cut = Render<AccountRegister>();
        FillValidForm(cut);

        cut.Find("[data-testid='account-register-submit']").Click();

        var error = cut.Find("[data-testid='account-register-error']");
        cut.WaitForAssertion(() => Assert.Equal("alert", error.GetAttribute("role")));
        Assert.Equal(
            "Tenés que consentir la transferencia de tus datos personales para crear la cuenta.",
            error.TextContent.Trim());
        _accountClient.Verify(
            c => c.RegisterAsync(It.IsAny<CustomerRegisterRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void Submit_AfterTicking_SendsThePublishedVersion()
    {
        UseConsent(TestDataTransferConsent.Enabled(textVersion: "2027-02-03"));
        AcceptRegistration();

        var cut = Render<AccountRegister>();
        FillValidForm(cut);
        cut.Find(Checkbox).Change(true);

        cut.Find("[data-testid='account-register-submit']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(SubmittedRequest()));
        Assert.Equal("2027-02-03", SubmittedRequest()!.DataTransferConsentVersion);
        cut.WaitForAssertion(() => Assert.EndsWith(
            "account/profile",
            Services.GetRequiredService<NavigationManager>().Uri));
    }

    [Fact]
    public void UntickingAfterTicking_BlocksTheSubmitAgain()
    {
        UseConsent(TestDataTransferConsent.Enabled());

        var cut = Render<AccountRegister>();
        FillValidForm(cut);
        cut.Find(Checkbox).Change(true);
        cut.Find(Checkbox).Change(false);

        cut.Find("[data-testid='account-register-submit']").Click();

        cut.WaitForAssertion(() => Assert.Contains(
            "Tenés que consentir la transferencia",
            cut.Find("[data-testid='account-register-error']").TextContent));
        Assert.Null(SubmittedRequest());
    }

    [Fact]
    public void ServerRejection_IsShownAsIs()
    {
        UseConsent(TestDataTransferConsent.Enabled());
        _accountClient
            .Setup(c => c.RegisterAsync(It.IsAny<CustomerRegisterRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerApiException(
                "El texto del consentimiento para transferir tus datos personales cambió. "
                + "Recargá la página, leelo de nuevo y volvé a marcar la casilla."));

        var cut = Render<AccountRegister>();
        FillValidForm(cut);
        cut.Find(Checkbox).Change(true);

        cut.Find("[data-testid='account-register-submit']").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "El texto del consentimiento para transferir tus datos personales cambió. "
            + "Recargá la página, leelo de nuevo y volvé a marcar la casilla.",
            cut.Find("[data-testid='account-register-error']").TextContent.Trim()));
    }
}
