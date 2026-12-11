using ArggonStores.Shared.Auth;
using ArggonStores.Web.Pages.Account;
using ArggonStores.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class AccountRegisterPageTest : BunitContext
{
    private readonly Mock<ICustomerSessionState> _customerSession = new();
    private readonly Mock<ICustomerAccountClient> _accountClient = new();

    public AccountRegisterPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _customerSession.Setup(s => s.GetAntiforgeryTokenAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync("csrf-token");

        Services.AddSingleton(_customerSession.Object);
        Services.AddSingleton(_accountClient.Object);
        Services.AddSingleton(TestDataTransferConsent.Disabled);
    }

    private static CustomerAuthResponse AuthResponse() => new()
    {
        AccessToken = "new-access-token",
        Customer = new CustomerDto { Id = Guid.NewGuid(), Email = "shopper@test.com", FullName = "Shopper Test" }
    };

    private void FillValidForm(IRenderedComponent<AccountRegister> cut)
    {
        cut.Find("[data-testid='account-register-name']").Input("Shopper Test");
        cut.Find("[data-testid='account-register-email']").Input("shopper@test.com");
        cut.Find("[data-testid='account-register-password']").Input("Passw0rd1");
        cut.Find("[data-testid='account-register-password-confirm']").Input("Passw0rd1");
    }

    [Fact]
    public void Render_ShowsPrivacyNoticeAndLink_BeforeCollection()
    {
        var cut = Render<AccountRegister>();

        var notice = cut.Find("[data-testid='account-register-privacy-notice']");
        Assert.Contains("Política de privacidad", notice.TextContent);
        Assert.NotEmpty(notice.QuerySelectorAll("a[href='/privacy']"));
        Assert.NotEmpty(notice.QuerySelectorAll("a[href='/terms']"));
    }

    [Fact]
    public void Render_ShowsVisibleLabels_ForEveryField()
    {
        var cut = Render<AccountRegister>();

        var labels = cut.FindAll("label").ToList();
        Assert.Equal(5, labels.Count);
        foreach (var label in labels)
        {
            Assert.NotNull(label.QuerySelector("input"));
            Assert.False(string.IsNullOrWhiteSpace(label.QuerySelector("span")?.TextContent));
        }

        var labelText = string.Concat(labels.Select(l => l.TextContent));
        Assert.Contains("Nombre completo", labelText);
        Assert.Contains("Email", labelText);
        Assert.Contains("Teléfono", labelText);
        Assert.Contains("Contraseña", labelText);
        Assert.Contains("Confirmar contraseña", labelText);
    }

    [Fact]
    public void WeakPassword_ShowsClientError_WithoutCallingApi()
    {
        var cut = Render<AccountRegister>();
        FillValidForm(cut);
        cut.Find("[data-testid='account-register-password']").Input("short");
        cut.Find("[data-testid='account-register-password-confirm']").Input("short");

        cut.Find("[data-testid='account-register-submit']").Click();

        Assert.Contains("al menos 8 caracteres",
            cut.Find("[data-testid='account-register-error']").TextContent);
        _accountClient.Verify(c => c.RegisterAsync(
            It.IsAny<CustomerRegisterRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Error_IsAnnounced_OnlyWhenNonEmpty()
    {
        var cut = Render<AccountRegister>();
        Assert.Empty(cut.FindAll("[data-testid='account-register-error']"));

        FillValidForm(cut);
        cut.Find("[data-testid='account-register-password']").Input("short");
        cut.Find("[data-testid='account-register-password-confirm']").Input("short");
        cut.Find("[data-testid='account-register-submit']").Click();

        var error = cut.Find("[data-testid='account-register-error']");
        Assert.Equal("alert", error.GetAttribute("role"));
        Assert.Contains("al menos 8 caracteres", error.TextContent);
    }

    [Fact]
    public void MismatchedPasswordConfirmation_ShowsClientError()
    {
        var cut = Render<AccountRegister>();
        FillValidForm(cut);
        cut.Find("[data-testid='account-register-password-confirm']").Input("Passw0rd2");

        cut.Find("[data-testid='account-register-submit']").Click();

        Assert.Contains("no coinciden",
            cut.Find("[data-testid='account-register-error']").TextContent);
        _accountClient.Verify(c => c.RegisterAsync(
            It.IsAny<CustomerRegisterRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void InvalidEmail_ShowsClientError()
    {
        var cut = Render<AccountRegister>();
        FillValidForm(cut);
        cut.Find("[data-testid='account-register-email']").Input("not-an-email");

        cut.Find("[data-testid='account-register-submit']").Click();

        Assert.Contains("email válido",
            cut.Find("[data-testid='account-register-error']").TextContent);
        _accountClient.Verify(c => c.RegisterAsync(
            It.IsAny<CustomerRegisterRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void ServerValidationError_IsRendered_AsIs()
    {
        var cut = Render<AccountRegister>();
        FillValidForm(cut);
        _accountClient
            .Setup(c => c.RegisterAsync(It.IsAny<CustomerRegisterRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerApiException("An account with this email already exists."));

        cut.Find("[data-testid='account-register-submit']").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "An account with this email already exists.",
            cut.Find("[data-testid='account-register-error']").TextContent.Trim()));
    }

    [Fact]
    public async Task Submit_DisabledWhileRegistering()
    {
        var cut = Render<AccountRegister>();
        FillValidForm(cut);
        var gate = new TaskCompletionSource<CustomerAuthResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _accountClient
            .Setup(c => c.RegisterAsync(It.IsAny<CustomerRegisterRequest>(), It.IsAny<CancellationToken>()))
            .Returns(gate.Task);

        await cut.InvokeAsync(() => cut.Find("[data-testid='account-register-submit']").Click());

        var button = cut.Find("[data-testid='account-register-submit']");
        Assert.True(button.HasAttribute("disabled"));
        Assert.Contains("Creando cuenta", button.TextContent);

        gate.SetResult(AuthResponse());
        cut.WaitForAssertion(() => Assert.False(button.HasAttribute("disabled")));
    }

    [Fact]
    public async Task Success_CallsRegister_AppliesSignIn_AndNavigatesToProfile()
    {
        var cut = Render<AccountRegister>();
        FillValidForm(cut);
        var auth = AuthResponse();
        _accountClient
            .Setup(c => c.RegisterAsync(It.IsAny<CustomerRegisterRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(auth);

        cut.Find("[data-testid='account-register-submit']").Click();

        cut.WaitForAssertion(() => Assert.EndsWith(
            "account/profile",
            Services.GetRequiredService<NavigationManager>().Uri));
        _accountClient.Verify(c => c.RegisterAsync(
            It.Is<CustomerRegisterRequest>(r =>
                r.FullName == "Shopper Test" &&
                r.Email == "shopper@test.com" &&
                r.Password == "Passw0rd1" &&
                r.Phone == null),
            It.IsAny<CancellationToken>()), Times.Once);
        _customerSession.Verify(s => s.ApplySignIn("new-access-token", auth.Customer), Times.Once);
        await Task.CompletedTask;
    }

    [Fact]
    public void Success_WithPhone_PassesTrimmedPhone()
    {
        var cut = Render<AccountRegister>();
        FillValidForm(cut);
        cut.Find("[data-testid='account-register-phone']").Input("  +51 999 888 777  ");
        _accountClient
            .Setup(c => c.RegisterAsync(It.IsAny<CustomerRegisterRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthResponse());

        cut.Find("[data-testid='account-register-submit']").Click();

        _accountClient.Verify(c => c.RegisterAsync(
            It.Is<CustomerRegisterRequest>(r => r.Phone == "+51 999 888 777"),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
