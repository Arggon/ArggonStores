using ArggonStores.Shared.Auth;
using ArggonStores.Web.Layouts;
using ArggonStores.Web.Services.Abstractions;
using Bunit.TestDoubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Components;

public class PublicLayoutTest : BunitContext
{
    private readonly Mock<ICustomerSessionState> _customerSession = new();
    private readonly Mock<IAuthState> _authState = new();

    public PublicLayoutTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _customerSession.Setup(s => s.InitializeAsync()).Returns(Task.CompletedTask);
        Services.AddSingleton(_customerSession.Object);

        _authState.Setup(s => s.InitializeAsync()).Returns(Task.CompletedTask);
        Services.AddSingleton(_authState.Object);
    }

    private void SetupStaffAuthenticated()
    {
        _authState.SetupGet(s => s.IsAuthenticated).Returns(true);
    }

    private void SetupModalModule() => JSInterop.SetupModule("./js/modalDialog.js");

    private const string DrawerToggle = "[data-testid='public-drawer-toggle']";
    private const string DrawerBackdrop = "[data-testid='public-drawer-backdrop']";
    private const string DrawerPanel = "#public-mobile-nav";

    private static Mock<IFeatureFlags> FlagMock(bool enabled, bool withdrawalRequestsEnabled = false)
    {
        var flags = new Mock<IFeatureFlags>();
        flags.SetupGet(x => x.IsMarketplaceEnabled).Returns(enabled);
        flags.SetupGet(x => x.IsWithdrawalRequestsEnabled).Returns(withdrawalRequestsEnabled);
        return flags;
    }

    private void SetupAuthenticated(string fullName = "Ana García", string email = "ana@example.com")
    {
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(true);
        _customerSession.SetupGet(s => s.Customer).Returns(new CustomerDto
        {
            Id = Guid.NewGuid(),
            FullName = fullName,
            Email = email
        });
    }

    [Fact]
    public void SkipLink_IsFirstFocusableElement_TargetsFocusableMain()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);
        Services.GetRequiredService<BunitNavigationManager>().NavigateTo("/storefront/principal?page=2&q=manzanas#viejo");

        var cut = Render<PublicLayout>();

        var skip = cut.Find("[data-testid='skip-to-main']");
        Assert.Equal("skip-to-main", cut.FindAll("a[href], button, input, select, textarea, [tabindex]")[0].GetAttribute("data-testid"));
        Assert.Equal("/storefront/principal?page=2&q=manzanas#main", skip.GetAttribute("href"));
        Assert.Equal("Saltar al contenido principal", skip.TextContent.Trim());
        Assert.Contains("skip-link", skip.ClassList);
        Assert.Contains("visually-hidden", skip.ClassList);

        var main = cut.Find("#main");
        Assert.Equal("main", main.TagName.ToLowerInvariant());
        Assert.Equal("-1", main.GetAttribute("tabindex"));
    }

    [Fact]
    public void MarketplaceEnabled_RendersMarketplaceLinks()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();

        Assert.NotEmpty(cut.FindAll("a[href=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/marketplace/stores\"]"));
    }

    [Fact]
    public void Brand_WrapsAtWordBoundary_InsteadOfClipping()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();

        var brand = cut.Find("a[href=\"/marketplace\"] span");
        Assert.Equal("ArggonStores", brand.TextContent);
        Assert.NotNull(brand.QuerySelector("wbr"));
        Assert.DoesNotContain("truncate", brand.ClassList);
        var header = cut.Find("header");
        Assert.Contains("min-h-16", header.ClassList);
        Assert.DoesNotContain("h-16", header.ClassList);
    }

    [Fact]
    public void MarketplaceDisabled_OmitsMarketplaceLinks_KeepsLoginLink()
    {
        Services.AddSingleton(FlagMock(enabled: false).Object);

        var cut = Render<PublicLayout>();

        Assert.Empty(cut.FindAll("a[href^=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/login\"]"));
    }

    [Fact]
    public void Guest_ShowsLoginLink_HidesAccountActions()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();

        Assert.NotEmpty(cut.FindAll("a[href=\"/login\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"header-customer-name\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"header-sign-out\"]"));
        Assert.Empty(cut.FindAll("a[href=\"/account/profile\"]"));
    }

    [Fact]
    public void Authenticated_ShowsIdentityProfileAndSignOut_HidesLoginLink()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);
        SetupAuthenticated();

        var cut = Render<PublicLayout>();

        Assert.Empty(cut.FindAll("a[href=\"/login\"]"));
        Assert.Equal("Ana García", cut.Find("[data-testid=\"header-customer-name\"]").TextContent.Trim());
        Assert.NotEmpty(cut.FindAll("a[href=\"/account/profile\"]"));
        Assert.NotEmpty(cut.FindAll("[data-testid=\"header-sign-out\"]"));
    }

    [Fact]
    public void Authenticated_EmptyFullName_FallsBackToEmail()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);
        SetupAuthenticated(fullName: "", email: "ana@example.com");

        var cut = Render<PublicLayout>();

        Assert.Equal("ana@example.com", cut.Find("[data-testid=\"header-customer-name\"]").TextContent.Trim());
    }

    [Fact]
    public void SignOut_CallsSessionSignOut_AndRaisesOnChange_ReturnsToGuestState()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);
        SetupAuthenticated();

        var cut = Render<PublicLayout>();

        _customerSession.Setup(s => s.LogoutAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        cut.Find("[data-testid=\"header-sign-out\"]").Click();

        _customerSession.Verify(s => s.LogoutAsync(It.IsAny<CancellationToken>()), Times.Once);
        _customerSession.Verify(s => s.SignOut(), Times.Never);

        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(false);
        _customerSession.SetupGet(s => s.Customer).Returns((CustomerDto?)null);
        _customerSession.Raise(s => s.OnChange += null);

        Assert.NotEmpty(cut.FindAll("a[href=\"/login\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"header-sign-out\"]"));
    }

    [Fact]
    public void LateSessionRestoration_FlipsHeaderWithoutReload()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();
        Assert.NotEmpty(cut.FindAll("a[href=\"/login\"]"));

        SetupAuthenticated();
        _customerSession.Raise(s => s.OnChange += null);

        Assert.Empty(cut.FindAll("a[href=\"/login\"]"));
        Assert.NotEmpty(cut.FindAll("[data-testid=\"header-customer-name\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/account/profile\"]"));
    }

    [Fact]
    public void Authenticated_MobileMenu_ShowsAccountActions_HidesLoginLink()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);
        SetupAuthenticated();
        SetupModalModule();

        var cut = Render<PublicLayout>();

        cut.Find(DrawerToggle).Click();

        var drawer = ".fixed.inset-0.z-50";
        Assert.Empty(cut.FindAll($"{drawer} a[href=\"/login\"]"));
        Assert.NotEmpty(cut.FindAll("[data-testid=\"drawer-customer-name\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/account/profile\"]"));
        Assert.NotEmpty(cut.FindAll("[data-testid=\"drawer-sign-out\"]"));
    }

    [Fact]
    public void MarketplaceEnabled_MobileMenu_RendersMarketplaceLinks()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);
        SetupModalModule();

        var cut = Render<PublicLayout>();

        cut.Find(DrawerToggle).Click();

        Assert.NotEmpty(cut.FindAll(".fixed.inset-0.z-50 a[href=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll(".fixed.inset-0.z-50 a[href=\"/marketplace/stores\"]"));
    }

    [Fact]
    public void MarketplaceDisabled_MobileMenu_OmitsMarketplaceLinks()
    {
        Services.AddSingleton(FlagMock(enabled: false).Object);
        SetupModalModule();

        var cut = Render<PublicLayout>();

        cut.Find(DrawerToggle).Click();

        Assert.NotEmpty(cut.FindAll(".fixed.inset-0.z-50"));
        Assert.Empty(cut.FindAll(".fixed.inset-0.z-50 a[href^=\"/marketplace\"]"));
    }

    [Fact]
    public void DarkFooter_SecondaryText_UsesAaMutedToken()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();

        var footer = cut.Find("footer");
        Assert.NotEmpty(footer.QuerySelectorAll(".text-on-dark-muted"));
        Assert.DoesNotContain("text-white/30", cut.Markup);
        Assert.DoesNotContain("text-white/40", cut.Markup);
    }

    [Fact]
    public void Footer_Guest_ShowsLoginLink_Authenticated_ShowsProfileLink()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();
        Assert.NotEmpty(cut.FindAll("footer a[href=\"/login\"]"));
        Assert.Empty(cut.FindAll("footer a[href=\"/account/profile\"]"));

        SetupAuthenticated();
        _customerSession.Raise(s => s.OnChange += null);

        Assert.Empty(cut.FindAll("footer a[href=\"/login\"]"));
        Assert.NotEmpty(cut.FindAll("footer a[href=\"/account/profile\"]"));
    }

    [Fact]
    public void Footer_LinksAllSupportAndLegalPages()
    {
        Services.AddSingleton(FlagMock(enabled: false).Object);

        var cut = Render<PublicLayout>();

        Assert.NotEmpty(cut.FindAll("footer a[href=\"/help\"]"));
        Assert.NotEmpty(cut.FindAll("footer a[href=\"/contact\"]"));
        Assert.NotEmpty(cut.FindAll("footer a[href=\"/privacy\"]"));
        Assert.NotEmpty(cut.FindAll("footer a[href=\"/terms\"]"));
        Assert.NotEmpty(cut.FindAll("footer a[href=\"/acuerdo\"]"));
        Assert.NotEmpty(cut.FindAll("footer a[href=\"/dpa\"]"));
    }

    [Fact]
    public void Footer_WithdrawalEnabled_ShowsTheArrepentimientoButton()
    {
        Services.AddSingleton(FlagMock(enabled: true, withdrawalRequestsEnabled: true).Object);

        var cut = Render<PublicLayout>();

        var button = cut.Find("[data-testid='footer-arrepentimiento']");
        Assert.Equal("/arrepentimiento", button.GetAttribute("href"));
        Assert.Contains("BOTÓN DE ARREPENTIMIENTO", button.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Footer_WithdrawalDisabled_HidesTheArrepentimientoButton()
    {
        Services.AddSingleton(FlagMock(enabled: true, withdrawalRequestsEnabled: false).Object);

        var cut = Render<PublicLayout>();

        Assert.Empty(cut.FindAll("[data-testid='footer-arrepentimiento']"));
    }

    [Fact]
    public void Footer_LegalColumnLinksSourceAndLicenseNotices()
    {
        Services.AddSingleton(FlagMock(enabled: false).Object);

        var cut = Render<PublicLayout>();

        var source = cut.Find("footer a[href=\"https://github.com/Arggon/ArggonStores\"]");
        Assert.Equal("Código fuente", source.TextContent.Trim());
        var notices = cut.Find("footer a[href=\"https://github.com/Arggon/ArggonStores/blob/master/NOTICE\"]");
        Assert.Equal("Licencias", notices.TextContent.Trim());
        Assert.Contains("text-sm", source.ClassList);
        Assert.Contains("text-on-dark-muted", source.ClassList);
        Assert.Contains("hover:text-white/80", source.ClassList);
        Assert.Contains("transition-colors", source.ClassList);
        Assert.Contains("text-sm", notices.ClassList);
        Assert.Contains("text-on-dark-muted", notices.ClassList);
        Assert.Contains("hover:text-white/80", notices.ClassList);
        Assert.Contains("transition-colors", notices.ClassList);
    }

    [Fact]
    public void Footer_HasNoDeadAnchors()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();

        Assert.All(
            cut.FindAll("footer a"),
            a => Assert.True(
                Uri.IsWellFormedUriString(a.GetAttribute("href"), UriKind.RelativeOrAbsolute)
                && a.GetAttribute("href") != "#",
                $"dead anchor in footer: {a.OuterHtml}"));
    }

    [Fact]
    public void Footer_UsesResponsiveFourColumnGrid()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();

        Assert.NotEmpty(cut.FindAll("footer [class~=\"sm:grid-cols-2\"]"));
        Assert.NotEmpty(cut.FindAll("footer [class~=\"lg:grid-cols-4\"]"));
    }


    [Fact]
    public void Boot_RestoresBothSessionContainers_ExactlyOnce()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        Render<PublicLayout>();

        _customerSession.Verify(s => s.InitializeAsync(), Times.Once);
        _authState.Verify(s => s.InitializeAsync(), Times.Once);
    }

    [Fact]
    public void CustomerSessionRestoredDuringBoot_FlipsHeaderToAccountMenu()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);
        _customerSession
            .Setup(s => s.InitializeAsync())
            .Callback(() =>
            {
                _customerSession.SetupGet(s => s.IsAuthenticated).Returns(true);
                _customerSession.SetupGet(s => s.Customer).Returns(new CustomerDto
                {
                    Id = Guid.NewGuid(),
                    FullName = "Ana García",
                    Email = "ana@example.com"
                });
                _customerSession.Raise(s => s.OnChange += null);
            })
            .Returns(Task.CompletedTask);

        var cut = Render<PublicLayout>();

        Assert.Empty(cut.FindAll("a[href=\"/login\"]"));
        Assert.Equal("Ana García", cut.Find("[data-testid=\"header-customer-name\"]").TextContent.Trim());
        Assert.NotEmpty(cut.FindAll("a[href=\"/account/profile\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"header-enter-pos\"]"));
    }

    [Fact]
    public void StaffSession_ShowsEnterPos_HidesLoginLinkAndCustomerMenu()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);
        SetupStaffAuthenticated();

        var cut = Render<PublicLayout>();

        var enterPos = cut.Find("[data-testid=\"header-enter-pos\"]");
        Assert.Equal("/pos", enterPos.GetAttribute("href"));
        Assert.Empty(cut.FindAll("a[href=\"/login\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"header-customer-name\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"header-sign-out\"]"));

        Assert.NotEmpty(cut.FindAll("[data-testid=\"footer-enter-pos\"]"));
        Assert.Empty(cut.FindAll("footer a[href=\"/login\"]"));
    }

    [Fact]
    public void StaffSession_MobileDrawer_ShowsEnterPos_HidesLoginLink()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);
        SetupStaffAuthenticated();
        SetupModalModule();

        var cut = Render<PublicLayout>();
        cut.Find(DrawerToggle).Click();

        var drawer = ".fixed.inset-0.z-50";
        Assert.NotEmpty(cut.FindAll("[data-testid=\"drawer-enter-pos\"]"));
        Assert.Empty(cut.FindAll($"{drawer} a[href=\"/login\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"drawer-customer-name\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"drawer-sign-out\"]"));
    }


    [Fact]
    public void Drawer_Closed_ToggleCollapsed_NoDialogSemantics_NoBackdrop()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();

        var toggle = cut.Find(DrawerToggle);
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        Assert.Equal("public-mobile-nav", toggle.GetAttribute("aria-controls"));
        Assert.Equal("Menú de navegación", toggle.GetAttribute("aria-label"));

        Assert.Empty(cut.FindAll(DrawerPanel));
        Assert.Empty(cut.FindAll(DrawerBackdrop));
        JSInterop.VerifyNotInvoke("activateDialog");
    }

    [Fact]
    public void Drawer_Open_ToggleExpanded_DialogSemantics_AndModalProtocolActivated()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();
        cut.Find(DrawerToggle).Click();

        Assert.Equal("true", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));

        var panel = cut.Find(DrawerPanel);
        Assert.Equal("dialog", panel.GetAttribute("role"));
        Assert.Equal("true", panel.GetAttribute("aria-modal"));
        Assert.Equal("-1", panel.GetAttribute("tabindex"));
        Assert.Equal("Menú de navegación", panel.GetAttribute("aria-label"));

        var backdrop = cut.Find(DrawerBackdrop);
        Assert.Equal("true", backdrop.GetAttribute("aria-hidden"));

        module.VerifyInvoke("activateDialog", 1);
        JSInterop.VerifyNotInvoke("deactivateDialog");
    }

    [Fact]
    public void Drawer_ToggleClosed_MenuUnmounted_AndProtocolReleased()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();
        cut.Find(DrawerToggle).Click();
        cut.Find(DrawerToggle).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("false", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
            Assert.Empty(cut.FindAll(DrawerPanel));
            Assert.Empty(cut.FindAll(DrawerBackdrop));
        });

        module.VerifyInvoke("activateDialog", 1);
        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public async Task Drawer_CloseThenReopenMidAnimation_StaysOpenAfterStaleContinuationFires()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();
        cut.Find(DrawerToggle).Click();
        cut.Find(DrawerToggle).Click();
        cut.Find(DrawerToggle).Click();

        Assert.Equal("true", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
        Assert.NotEmpty(cut.FindAll(DrawerPanel));
        Assert.NotEmpty(cut.FindAll(DrawerBackdrop));

        await Task.Delay(500);
        Assert.Equal("true", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
        Assert.NotEmpty(cut.FindAll(DrawerPanel));
        Assert.NotEmpty(cut.FindAll(DrawerBackdrop));

        module.VerifyInvoke("activateDialog", 2);
        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public void Drawer_BackdropClick_Closes_AndReleasesProtocol()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();
        cut.Find(DrawerToggle).Click();
        cut.Find(DrawerBackdrop).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("false", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
            Assert.Empty(cut.FindAll(DrawerPanel));
            Assert.Empty(cut.FindAll(DrawerBackdrop));
        });
        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public void Drawer_LinkClick_Closes_AndReleasesProtocol()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();
        cut.Find(DrawerToggle).Click();
        cut.Find($"{DrawerPanel} a[href=\"/login\"]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("false", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
            Assert.Empty(cut.FindAll(DrawerPanel));
        });
        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public async Task Drawer_EscapeClose_ReleasesProtocol()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();
        cut.Find(DrawerToggle).Click();
        module.VerifyInvoke("activateDialog", 1);

        await cut.InvokeAsync(() => cut.Instance.OnEscape());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("false", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
            Assert.Empty(cut.FindAll(DrawerPanel));
        });
        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public async Task Drawer_Escape_WhenClosed_IsNoOp()
    {
        SetupModalModule();
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();

        await cut.InvokeAsync(() => cut.Instance.OnEscape());

        Assert.Empty(cut.FindAll(DrawerPanel));
        JSInterop.VerifyNotInvoke("activateDialog");
        JSInterop.VerifyNotInvoke("deactivateDialog");
    }

    [Fact]
    public async Task Drawer_Open_Dispose_ReleasesProtocol()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();
        cut.Find(DrawerToggle).Click();
        module.VerifyInvoke("activateDialog", 1);

        await cut.Instance.DisposeAsync();

        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public void StaffSession_TakesPrecedenceOverCustomerSession()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);
        SetupStaffAuthenticated();
        SetupAuthenticated();

        var cut = Render<PublicLayout>();

        Assert.NotEmpty(cut.FindAll("[data-testid=\"header-enter-pos\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"header-customer-name\"]"));
        Assert.Empty(cut.FindAll("a[href=\"/login\"]"));
    }

    [Fact]
    public void LateStaffSessionRestoration_FlipsHeaderWithoutReload()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();
        Assert.NotEmpty(cut.FindAll("a[href=\"/login\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"header-enter-pos\"]"));

        SetupStaffAuthenticated();
        _authState.Raise(s => s.OnChange += null);

        Assert.NotEmpty(cut.FindAll("[data-testid=\"header-enter-pos\"]"));
        Assert.Empty(cut.FindAll("a[href=\"/login\"]"));
    }

    [Fact]
    public void CustomerSignOut_WithOnlyCustomerSession_ReturnsToLoginLink()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);
        SetupAuthenticated();

        var cut = Render<PublicLayout>();

        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(false);
        _customerSession.SetupGet(s => s.Customer).Returns((CustomerDto?)null);
        _customerSession.Raise(s => s.OnChange += null);

        Assert.NotEmpty(cut.FindAll("a[href=\"/login\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"header-enter-pos\"]"));
    }
}
