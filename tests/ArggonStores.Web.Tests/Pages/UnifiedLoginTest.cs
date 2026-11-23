using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Models;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Pages.Account;
using ArggonStores.Web.Services.Abstractions;
using Bunit.TestDoubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArggonStores.Web.Tests.Pages;








public class UnifiedLoginTest : BunitContext
{
    private readonly Mock<IApiClient> _apiClient = new();
    private readonly Mock<IAuthState> _authState = new();
    private readonly Mock<ICustomerSessionState> _customerSession = new();
    private readonly Mock<ICustomerAccountClient> _accountClient = new();


    private readonly List<string> _attemptOrder = new();

    public UnifiedLoginTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _customerSession.Setup(s => s.InitializeAsync()).Returns(Task.CompletedTask);
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(false);

        _authState.Setup(s => s.InitializeAsync()).Returns(Task.CompletedTask);

        Services.AddSingleton(_apiClient.Object);
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_customerSession.Object);
        Services.AddSingleton(_accountClient.Object);
    }

    private static LoginResponse StaffResponse(string username = "admin") => new()
    {
        AccessToken = "staff-access-token",
        RefreshToken = "staff-refresh-token",
        User = new UserDto { Id = Guid.NewGuid(), Username = username, FullName = "Admin", Role = "Manager" }
    };

    private static CustomerAuthResponse CustomerResponse(string email = "jane@test.com") => new()
    {
        AccessToken = "customer-access-token",
        Customer = new CustomerDto { Id = Guid.NewGuid(), Email = email, FullName = "Jane Doe" }
    };

    private void SetupStaffSuccess()
    {
        _apiClient
            .Setup(c => c.PostAsync<LoginResponse>(It.IsAny<string>(), It.IsAny<object>()))
            .ReturnsAsync(StaffResponse())
            .Callback(() => _attemptOrder.Add("staff"));
    }

    private void SetupStaffInvalidCredentials()
    {
        _apiClient
            .Setup(c => c.PostAsync<LoginResponse>(It.IsAny<string>(), It.IsAny<object>()))
            .ThrowsAsync(new ApiException(401, null, "Unauthorized"))
            .Callback(() => _attemptOrder.Add("staff"));
    }

    private void SetupStaffRateLimited()
    {
        _apiClient
            .Setup(c => c.PostAsync<LoginResponse>(It.IsAny<string>(), It.IsAny<object>()))
            .ThrowsAsync(new ApiException(429, null, "Demasiados intentos. Intentá nuevamente en 15 minutos"))
            .Callback(() => _attemptOrder.Add("staff"));
    }

    private void SetupStaffServerError()
    {
        _apiClient
            .Setup(c => c.PostAsync<LoginResponse>(It.IsAny<string>(), It.IsAny<object>()))
            .ThrowsAsync(new ApiException(500, null, "Internal Server Error"))
            .Callback(() => _attemptOrder.Add("staff"));
    }

    private void SetupCustomerServerError()
    {



        _accountClient
            .Setup(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerApiException("Email o contraseña incorrectos.", 500))
            .Callback(() => _attemptOrder.Add("customer"));
    }

    private void SetupCustomerSuccess()
    {
        var auth = CustomerResponse();
        _accountClient
            .Setup(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(auth)
            .Callback(() =>
            {
                _attemptOrder.Add("customer");
                _customerSession.SetupGet(s => s.IsAuthenticated).Returns(true);
            });
    }

    private void SetupCustomerInvalidCredentials()
    {
        _accountClient
            .Setup(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerApiException("Email o contraseña incorrectos."))
            .Callback(() => _attemptOrder.Add("customer"));
    }

    private void SetupCustomerRateLimited()
    {
        _accountClient
            .Setup(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerApiException("Demasiados intentos. Intentá nuevamente en 15 minutos"))
            .Callback(() => _attemptOrder.Add("customer"));
    }

    private IRenderedComponent<Login> SubmitLoginForm(string identifier, string password = "Passw0rd1!")
    {
        var cut = Render<Login>();


        cut.Find("[data-testid='login-username']").Change(identifier);
        cut.Find("[data-testid='login-password']").Input(password);
        cut.Find("form").Submit();
        return cut;
    }



    [Fact]
    public void StaffIdentifier_StaffBackendSucceeds_AdoptsStaffSession_NavigatesToPosHome()
    {
        SetupStaffSuccess();

        var cut = SubmitLoginForm("admin");

        cut.WaitForAssertion(() =>
            _authState.Verify(s => s.LoginWithResponseAsync(It.Is<LoginResponse>(r => r.AccessToken == "staff-access-token")), Times.Once));
        Assert.Equal(["staff"], _attemptOrder);
        _customerSession.Verify(s => s.ApplySignIn(It.IsAny<string>(), It.IsAny<CustomerDto>()), Times.Never);

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        var navigation = Assert.Single(nav.History);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Home, navigation.Uri);
    }

    [Fact]
    public void EmailIdentifier_CustomerBackendSucceeds_AdoptsCustomerSession_NavigatesToMarketplace()
    {



        SetupCustomerSuccess();

        var cut = SubmitLoginForm("jane@test.com");

        cut.WaitForAssertion(() =>
            _customerSession.Verify(s => s.ApplySignIn("customer-access-token", It.IsAny<CustomerDto>()), Times.Once));
        Assert.Equal(["customer"], _attemptOrder);
        _authState.Verify(s => s.LoginWithResponseAsync(It.IsAny<LoginResponse>()), Times.Never);
        _apiClient.Verify(c => c.PostAsync<LoginResponse>(It.IsAny<string>(), It.IsAny<object>()), Times.Never);

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        var navigation = Assert.Single(nav.History);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Marketplace, navigation.Uri);
    }

    [Fact]
    public void EmailIdentifier_CustomerBackendRejects_FallsBackToStaff()
    {


        SetupCustomerInvalidCredentials();
        SetupStaffSuccess();

        var cut = SubmitLoginForm("ops@arggonstores.com");

        cut.WaitForAssertion(() =>
            _authState.Verify(s => s.LoginWithResponseAsync(It.Is<LoginResponse>(r => r.AccessToken == "staff-access-token")), Times.Once));
        Assert.Equal(["customer", "staff"], _attemptOrder);
        _customerSession.Verify(s => s.ApplySignIn(It.IsAny<string>(), It.IsAny<CustomerDto>()), Times.Never);

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        var navigation = Assert.Single(nav.History);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Home, navigation.Uri);
    }

    [Fact]
    public void CustomerRequest_IsSentWithEmailAsIdentifier()
    {
        SetupStaffInvalidCredentials();
        SetupCustomerSuccess();

        var cut = SubmitLoginForm("jane@test.com");

        cut.WaitForAssertion(() =>
            _accountClient.Verify(c => c.LoginAsync(
                It.Is<CustomerLoginRequest>(r => r.Email == "jane@test.com" && r.Password == "Passw0rd1!"),
                It.IsAny<CancellationToken>()), Times.Once));
    }

    [Fact]
    public void BothBackendsReject_ShowsSingleGenericError_AndStaysOnForm()
    {
        SetupStaffInvalidCredentials();
        SetupCustomerInvalidCredentials();

        var cut = SubmitLoginForm("ghost");

        cut.WaitForAssertion(() => Assert.Contains("Usuario, email o contraseña inválidos", cut.Markup));
        Assert.Equal(["staff", "customer"], _attemptOrder);
        _authState.Verify(s => s.LoginWithResponseAsync(It.IsAny<LoginResponse>()), Times.Never);
        _customerSession.Verify(s => s.ApplySignIn(It.IsAny<string>(), It.IsAny<CustomerDto>()), Times.Never);
    }

    [Fact]
    public void StaffRateLimited_ShowsRateLimitMessage_DoesNotAttemptCustomerBackend()
    {


        SetupStaffRateLimited();

        var cut = SubmitLoginForm("admin");

        cut.WaitForAssertion(() => Assert.Contains("Demasiados intentos", cut.Markup));
        Assert.Equal(["staff"], _attemptOrder);
        _accountClient.Verify(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void CustomerRateLimited_ShowsRateLimitMessage_DoesNotAttemptStaffBackend()
    {
        SetupCustomerRateLimited();

        var cut = SubmitLoginForm("jane@test.com");

        cut.WaitForAssertion(() => Assert.Contains("Demasiados intentos", cut.Markup));
        Assert.Equal(["customer"], _attemptOrder);
        _apiClient.Verify(c => c.PostAsync<LoginResponse>(It.IsAny<string>(), It.IsAny<object>()), Times.Never);
    }








    [Fact]
    public void StaffServerError_ShowsRetryHint_NeverInvalidCredentials_DoesNotAttemptCustomerBackend()
    {
        SetupStaffServerError();

        var cut = SubmitLoginForm("admin");

        cut.WaitForAssertion(() => Assert.Contains("No se pudo iniciar sesión. Intentá de nuevo.", cut.Markup));
        Assert.DoesNotContain("Usuario, email o contraseña inválidos", cut.Markup);
        Assert.Equal(["staff"], _attemptOrder);
        _accountClient.Verify(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void CustomerServerError_ShowsRetryHint_NeverInvalidCredentials_DoesNotAttemptStaffBackend()
    {
        SetupCustomerServerError();

        var cut = SubmitLoginForm("jane@test.com");

        cut.WaitForAssertion(() => Assert.Contains("No se pudo iniciar sesión. Intentá de nuevo.", cut.Markup));
        Assert.DoesNotContain("Usuario, email o contraseña inválidos", cut.Markup);
        Assert.Equal(["customer"], _attemptOrder);
        _apiClient.Verify(c => c.PostAsync<LoginResponse>(It.IsAny<string>(), It.IsAny<object>()), Times.Never);
    }

    [Fact]
    public void CustomerServerError_AfterStaffInvalidCredentials_ShowsRetryHint_NotInvalidCredentials()
    {




        SetupStaffInvalidCredentials();
        SetupCustomerServerError();

        var cut = SubmitLoginForm("admin2");

        cut.WaitForAssertion(() => Assert.Contains("No se pudo iniciar sesión. Intentá de nuevo.", cut.Markup));
        Assert.DoesNotContain("Usuario, email o contraseña inválidos", cut.Markup);
        Assert.Equal(["staff", "customer"], _attemptOrder);
    }

    [Fact]
    public void CustomerCsrfUnavailable_ShowsRetryHint_DoesNotAttemptStaffBackend()
    {



        _accountClient
            .Setup(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerCsrfUnavailableException("No pudimos verificar tu sesión. Volvé a intentarlo en unos segundos."))
            .Callback(() => _attemptOrder.Add("customer"));

        var cut = SubmitLoginForm("jane@test.com");

        cut.WaitForAssertion(() => Assert.Contains("No pudimos verificar tu sesión", cut.Markup));
        Assert.Equal(["customer"], _attemptOrder);
        Assert.DoesNotContain("Usuario, email o contraseña inválidos", cut.Markup);
        _apiClient.Verify(c => c.PostAsync<LoginResponse>(It.IsAny<string>(), It.IsAny<object>()), Times.Never);
    }

    [Fact]
    public void StaffFirstIdentifier_CustomerCsrfUnavailable_KeepsRetryHint_NotGenericMessage()
    {



        SetupStaffInvalidCredentials();
        _accountClient
            .Setup(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerCsrfUnavailableException("Demasiados intentos. Intentá nuevamente en 60 segundos"))
            .Callback(() => _attemptOrder.Add("customer"));

        var cut = SubmitLoginForm("admin2");

        cut.WaitForAssertion(() => Assert.Contains("Demasiados intentos. Intentá nuevamente en 60 segundos", cut.Markup));
        Assert.Equal(["staff", "customer"], _attemptOrder);
        Assert.DoesNotContain("Usuario, email o contraseña inválidos", cut.Markup);
    }

    [Fact]
    public void AlreadySignedInCustomer_ShowsSignedInPanel_InsteadOfForm()
    {
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(true);

        var cut = Render<Login>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='login-already-signed-in']")));
        Assert.Empty(cut.FindAll("[data-testid='login-submit']"));
        Assert.NotEmpty(cut.FindAll("a[href='/account/profile']"));
        Assert.NotEmpty(cut.FindAll("a[href='/account/orders']"));
    }

    [Fact]
    public void OffersCustomerRegistrationLink()
    {
        var cut = Render<Login>();

        Assert.NotEmpty(cut.FindAll("a[href='/account/register']"));
    }



    [Fact]
    public void LocalReturnUrl_IsHonoredAfterCustomerSignIn()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/login?returnUrl=%2Fmarketplace%2Fstores");
        SetupStaffInvalidCredentials();
        SetupCustomerSuccess();

        var cut = SubmitLoginForm("jane@test.com");

        cut.WaitForAssertion(() =>
            _customerSession.Verify(s => s.ApplySignIn(It.IsAny<string>(), It.IsAny<CustomerDto>()), Times.Once));


        var nav = Services.GetRequiredService<BunitNavigationManager>();
        Assert.EndsWith("/marketplace/stores", nav.Uri);
        Assert.Contains(nav.History, h => h.Uri == "/marketplace/stores");
    }

    [Fact]
    public void AbsoluteReturnUrl_IsIgnored_NavigatesToMarketplace()
    {

        Services.GetRequiredService<NavigationManager>().NavigateTo("/login?returnUrl=https%3A%2F%2Fevil.example%2Fphish");
        SetupStaffInvalidCredentials();
        SetupCustomerSuccess();

        var cut = SubmitLoginForm("jane@test.com");

        cut.WaitForAssertion(() =>
            _customerSession.Verify(s => s.ApplySignIn(It.IsAny<string>(), It.IsAny<CustomerDto>()), Times.Once));
        var nav = Services.GetRequiredService<BunitNavigationManager>();
        Assert.EndsWith("/marketplace", nav.Uri);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Marketplace, nav.History.Last(h => h.Uri != "/login?returnUrl=https%3A%2F%2Fevil.example%2Fphish").Uri);
    }



    [Fact]
    public void LegacyAccountLoginUrl_RedirectsToLogin_PreservingQuery()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/account/login?returnUrl=%2Fmarketplace");

        Render<AccountLogin>();

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        Assert.EndsWith("/login?returnUrl=%2Fmarketplace", nav.Uri);
        Assert.Contains(nav.History, h => h.Uri == "login?returnUrl=%2Fmarketplace");
    }



    [Fact]
    public void CredentialInputs_AssociatedFloatingLabels()
    {



        var cut = Render<Login>();

        var username = cut.Find("[data-testid='login-username']");
        var password = cut.Find("[data-testid='login-password']");

        Assert.Equal("login-username", username.GetAttribute("id"));
        Assert.Equal("login-password", password.GetAttribute("id"));
        Assert.Equal("Usuario o email", cut.Find("label[for='login-username']").TextContent);
        Assert.Equal("Contraseña", cut.Find("label[for='login-password']").TextContent);
    }

    [Fact]
    public void ErrorAnnouncement_SingleAssertiveAlert_NoRedundantAriaLive()
    {





        SetupStaffInvalidCredentials();
        SetupCustomerInvalidCredentials();

        var cut = Render<Login>();



        Assert.Single(cut.FindAll("[role='alert']"));
        Assert.Empty(cut.FindAll("[aria-live]"));

        cut.Find("[data-testid='login-username']").Change("ghost");
        cut.Find("[data-testid='login-password']").Input("Passw0rd1!");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
            Assert.Contains("Usuario, email o contraseña inválidos", cut.Find("div[role='alert']").TextContent));



        Assert.Single(cut.FindAll("[role='alert']"));
        Assert.Empty(cut.FindAll("[aria-live]"));
    }
}
