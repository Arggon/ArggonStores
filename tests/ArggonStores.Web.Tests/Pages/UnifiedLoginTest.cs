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

/// <summary>
/// Unified sign-in page (spec unified-login-marketplace-header-140): one /login page
/// for every role. The staff and customer identity backends stay separate; the page
/// orchestrates the attempt order (identifier containing '@' tries customers first),
/// stops on rate limiting, honors a local returnUrl for customers, and shows a
/// signed-in panel to customers who are already authenticated.
/// </summary>
public class UnifiedLoginTest : BunitContext
{
    private readonly Mock<IApiClient> _apiClient = new();
    private readonly Mock<IAuthState> _authState = new();
    private readonly Mock<ICustomerSessionState> _customerSession = new();
    private readonly Mock<ICustomerAccountClient> _accountClient = new();

    /// <summary>Records cross-backend attempt order ("staff" / "customer").</summary>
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
            .ThrowsAsync(new ApiException(429, null, "Demasiados intentos. Intente nuevamente en 15 minutos"))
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
        // The customer HTTP layer stamps the HTTP status onto the exception
        // (bug-misleading-failure-states): a 500 with the credentials fallback
        // message must still be classifiable as a server error by status alone.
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
            .ThrowsAsync(new CustomerApiException("Demasiados intentos. Intente nuevamente en 15 minutos"))
            .Callback(() => _attemptOrder.Add("customer"));
    }

    private IRenderedComponent<Login> SubmitLoginForm(string identifier, string password = "Passw0rd1!")
    {
        var cut = Render<Login>();
        // The identifier field binds with plain @bind (onchange); the password field
        // binds @bind:event="oninput" — each helper matches its bound event.
        cut.Find("[data-testid='login-username']").Change(identifier);
        cut.Find("[data-testid='login-password']").Input(password);
        cut.Find("form").Submit();
        return cut;
    }

    // ── Requirement: single unified sign-in page ──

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
        // Ordering heuristic: an email-shaped identifier goes to the customer backend
        // first; when it succeeds, the staff endpoint must not have been touched
        // (saves rate-limit budget per spec unified-login-marketplace-header-140).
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
        // Staff usernames may be email-shaped: a customer rejection on an email
        // identifier must still try the staff backend before giving up.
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
        // The per-IP Login partition is shared: after a 429 the fallback attempt
        // must not spend (or wait on) the exhausted budget.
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

    // ── Requirement: server errors never read as invalid credentials ──
    // (bug-misleading-failure-states) A 5xx from either backend says nothing
    // about the credentials: the honest retry copy replaces "Usuario, email o
    // contraseña inválidos", and the fallback attempt does not spend more of
    // the shared per-IP budget against a struggling server (same doctrine as
    // the rate-limit paths).

    [Fact]
    public void StaffServerError_ShowsRetryHint_NeverInvalidCredentials_DoesNotAttemptCustomerBackend()
    {
        SetupStaffServerError();

        var cut = SubmitLoginForm("admin");

        cut.WaitForAssertion(() => Assert.Contains("No se pudo iniciar sesión. Intenta de nuevo.", cut.Markup));
        Assert.DoesNotContain("Usuario, email o contraseña inválidos", cut.Markup);
        Assert.Equal(["staff"], _attemptOrder);
        _accountClient.Verify(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void CustomerServerError_ShowsRetryHint_NeverInvalidCredentials_DoesNotAttemptStaffBackend()
    {
        SetupCustomerServerError();

        var cut = SubmitLoginForm("jane@test.com");

        cut.WaitForAssertion(() => Assert.Contains("No se pudo iniciar sesión. Intenta de nuevo.", cut.Markup));
        Assert.DoesNotContain("Usuario, email o contraseña inválidos", cut.Markup);
        Assert.Equal(["customer"], _attemptOrder);
        _apiClient.Verify(c => c.PostAsync<LoginResponse>(It.IsAny<string>(), It.IsAny<object>()), Times.Never);
    }

    [Fact]
    public void CustomerServerError_AfterStaffInvalidCredentials_ShowsRetryHint_NotInvalidCredentials()
    {
        // Staff-first identifier: the staff attempt legitimately 401s, then the
        // customer backend 500s. The combined fallback message must be the
        // server-error hint, not the credentials lie — the server answered
        // wrongly on the only backend left to verify against.
        SetupStaffInvalidCredentials();
        SetupCustomerServerError();

        var cut = SubmitLoginForm("admin2");

        cut.WaitForAssertion(() => Assert.Contains("No se pudo iniciar sesión. Intenta de nuevo.", cut.Markup));
        Assert.DoesNotContain("Usuario, email o contraseña inválidos", cut.Markup);
        Assert.Equal(["staff", "customer"], _attemptOrder);
    }

    [Fact]
    public void CustomerCsrfUnavailable_ShowsRetryHint_DoesNotAttemptStaffBackend()
    {
        // bug-storefront-session-budgets-lockout: when the antiforgery bootstrap fails the
        // login never reached the endpoint — showing "invalid credentials" (or spending a
        // staff attempt) would be wrong.
        _accountClient
            .Setup(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerCsrfUnavailableException("No pudimos verificar tu sesión. Vuelve a intentarlo en unos segundos."))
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
        // Staff-first ordering (identifier without '@'): the staff attempt legitimately
        // 401s, then the customer attempt cannot be verified. The final message must be
        // the retry hint, not the combined "invalid credentials" lie.
        SetupStaffInvalidCredentials();
        _accountClient
            .Setup(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerCsrfUnavailableException("Demasiados intentos. Intente nuevamente en 60 segundos"))
            .Callback(() => _attemptOrder.Add("customer"));

        var cut = SubmitLoginForm("admin2");

        cut.WaitForAssertion(() => Assert.Contains("Demasiados intentos. Intente nuevamente en 60 segundos", cut.Markup));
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

    // ── Requirement: return URL safety ──

    [Fact]
    public void LocalReturnUrl_IsHonoredAfterCustomerSignIn()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/login?returnUrl=%2Fmarketplace%2Fstores");
        SetupStaffInvalidCredentials();
        SetupCustomerSuccess();

        var cut = SubmitLoginForm("jane@test.com");

        cut.WaitForAssertion(() =>
            _customerSession.Verify(s => s.ApplySignIn(It.IsAny<string>(), It.IsAny<CustomerDto>()), Times.Once));
        // The final URI is the contract (bUnit's history log interleaves the test's
        // own initial navigation, so the last entry is not necessarily the sign-in's).
        var nav = Services.GetRequiredService<BunitNavigationManager>();
        Assert.EndsWith("/marketplace/stores", nav.Uri);
        Assert.Contains(nav.History, h => h.Uri == "/marketplace/stores");
    }

    [Fact]
    public void AbsoluteReturnUrl_IsIgnored_NavigatesToMarketplace()
    {
        // Open-redirect guard: only same-app relative paths are honored.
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

    // ── Requirement: legacy customer sign-in URL redirects ──

    [Fact]
    public void LegacyAccountLoginUrl_RedirectsToLogin_PreservingQuery()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/account/login?returnUrl=%2Fmarketplace");

        Render<AccountLogin>();

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        Assert.EndsWith("/login?returnUrl=%2Fmarketplace", nav.Uri);
        Assert.Contains(nav.History, h => h.Uri == "login?returnUrl=%2Fmarketplace");
    }

    // ── Requirement: error container announcement semantics ──

    [Fact]
    public void CredentialInputs_AssociatedFloatingLabels()
    {
        // bug-missing-accessible-names-and-labels: the floating labels are the visible
        // accessible names of the credential inputs; for/id keeps them associated
        // (axe label rule) without changing the floating-label design.
        var cut = Render<Login>();

        var username = cut.Find("[data-testid='login-username']");
        var password = cut.Find("[data-testid='login-password']");

        Assert.Equal("login-username", username.GetAttribute("id"));
        Assert.Equal("login-password", password.GetAttribute("id"));
        Assert.Equal("Usuario o Email", cut.Find("label[for='login-username']").TextContent);
        Assert.Equal("Contraseña", cut.Find("label[for='login-password']").TextContent);
    }

    [Fact]
    public void ErrorAnnouncement_SingleAssertiveAlert_NoRedundantAriaLive()
    {
        // bug-login-live-region-role-conflict: role="alert" carries implicit assertive
        // live-region semantics; pairing it with an explicit aria-live attribute made
        // screen-reader announcements conflicting/unpredictable. Codebase doctrine
        // (Toast, Cart, Receipt): role="alert" alone for error one-shots — polite
        // aria-live is reserved for non-error status channels (cart sync, product list).
        SetupStaffInvalidCredentials();
        SetupCustomerInvalidCredentials();

        var cut = Render<Login>();

        // The reserved error region exists before any failure, already carrying the
        // single assertive announcer and no competing live attribute.
        Assert.Single(cut.FindAll("[role='alert']"));
        Assert.Empty(cut.FindAll("[aria-live]"));

        cut.Find("[data-testid='login-username']").Change("ghost");
        cut.Find("[data-testid='login-password']").Input("Passw0rd1!");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
            Assert.Contains("Usuario, email o contraseña inválidos", cut.Find("div[role='alert']").TextContent));

        // Still exactly one assertive announcer and zero aria-live attributes: the
        // message is announced once, assertively, with no duplicate polite channel.
        Assert.Single(cut.FindAll("[role='alert']"));
        Assert.Empty(cut.FindAll("[aria-live]"));
    }
}
