using ArggonStores.Shared.Auth;
using ArggonStores.Web.Layouts;
using ArggonStores.Web.Services.Abstractions;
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

        // Default: guest with a completed (no-op) initialization — both session
        // containers start anonymous so the header renders "Iniciar Sesión".
        _customerSession.Setup(s => s.InitializeAsync()).Returns(Task.CompletedTask);
        Services.AddSingleton(_customerSession.Object);

        // PublicLayout bootstraps the staff container too (spec
        // unified-login-marketplace-header-140); guests must stay guests after it.
        _authState.Setup(s => s.InitializeAsync()).Returns(Task.CompletedTask);
        Services.AddSingleton(_authState.Object);
    }

    private void SetupStaffAuthenticated()
    {
        _authState.SetupGet(s => s.IsAuthenticated).Returns(true);
    }

    private static Mock<IFeatureFlags> FlagMock(bool enabled)
    {
        var flags = new Mock<IFeatureFlags>();
        flags.SetupGet(x => x.IsMarketplaceEnabled).Returns(enabled);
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
    public void MarketplaceEnabled_RendersMarketplaceLinks()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();

        Assert.NotEmpty(cut.FindAll("a[href=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/marketplace/stores\"]"));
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

        cut.Find("[data-testid=\"header-sign-out\"]").Click();

        _customerSession.Verify(s => s.SignOut(), Times.Once);

        // Real CustomerSessionState raises OnChange from SignOut(); simulate that
        // the state flipped back to guest and the header re-rendered.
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

        // Boot renders guest state while CustomerSession is still restoring.
        var cut = Render<PublicLayout>();
        Assert.NotEmpty(cut.FindAll("a[href=\"/login\"]"));

        // Restoration completes: state flips and OnChange fires.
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

        var cut = Render<PublicLayout>();

        cut.Find("button[aria-label=\"Abrir menú\"]").Click();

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

        var cut = Render<PublicLayout>();

        cut.Find("button[aria-label=\"Abrir menú\"]").Click();

        Assert.NotEmpty(cut.FindAll(".fixed.inset-0.z-50 a[href=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll(".fixed.inset-0.z-50 a[href=\"/marketplace/stores\"]"));
    }

    [Fact]
    public void MarketplaceDisabled_MobileMenu_OmitsMarketplaceLinks()
    {
        Services.AddSingleton(FlagMock(enabled: false).Object);

        var cut = Render<PublicLayout>();

        cut.Find("button[aria-label=\"Abrir menú\"]").Click();

        Assert.NotEmpty(cut.FindAll(".fixed.inset-0.z-50"));
        Assert.Empty(cut.FindAll(".fixed.inset-0.z-50 a[href^=\"/marketplace\"]"));
    }

    [Fact]
    public void DarkFooter_SecondaryText_UsesAaMutedToken()
    {
        // WCAG 2.1 AA regression (bug-issue-52): text-white/30 and text-white/40 fail
        // 4.5:1 on chrome-dark/chrome-dark-hover; informational text must use text-on-dark-muted.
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
        // task-issue-53: Support + Legal sections are back, pointing to the real
        // static pages (Pages/Public/), which render regardless of the marketplace
        // feature flag — so the links are valid in both guest and flagged-off states.
        Services.AddSingleton(FlagMock(enabled: false).Object);

        var cut = Render<PublicLayout>();

        Assert.NotEmpty(cut.FindAll("footer a[href=\"/help\"]"));
        Assert.NotEmpty(cut.FindAll("footer a[href=\"/contact\"]"));
        Assert.NotEmpty(cut.FindAll("footer a[href=\"/privacy\"]"));
        Assert.NotEmpty(cut.FindAll("footer a[href=\"/terms\"]"));
    }

    [Fact]
    public void Footer_HasNoDeadAnchors()
    {
        // Criterion from archived change 2026-09-10-fix-public-layout-footer-dead-links:
        // every rendered footer anchor must point to a real destination.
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
        // Re-adding Support + Legal restores the 3-4 column layout (1 on mobile,
        // 2 on sm, 4 on lg); verified via the responsive grid classes.
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();

        Assert.NotEmpty(cut.FindAll("footer [class~=\"sm:grid-cols-2\"]"));
        Assert.NotEmpty(cut.FindAll("footer [class~=\"lg:grid-cols-4\"]"));
    }

    // ── R3 (spec unified-login-marketplace-header-140): contextual header ──

    [Fact]
    public void Boot_RestoresBothSessionContainers_ExactlyOnce()
    {
        // Header-only public pages (e.g. /marketplace) render no CustomerAuthGate and
        // no StorefrontCatalog: the layout itself must bootstrap both containers, or a
        // hard reload with a valid session on file would keep the header in the guest
        // state forever (PR #479 review gap). The containers' guards make this a no-op
        // on pages that bootstrap them again (gate/catalog/POS layouts).
        Services.AddSingleton(FlagMock(enabled: true).Object);

        Render<PublicLayout>();

        _customerSession.Verify(s => s.InitializeAsync(), Times.Once);
        _authState.Verify(s => s.InitializeAsync(), Times.Once);
    }

    [Fact]
    public void CustomerSessionRestoredDuringBoot_FlipsHeaderToAccountMenu()
    {
        // Mirror of the staff restoration test below, for the customer container: the
        // boot-time restore completes asynchronously, OnChange fires, and the header
        // leaves the guest state without a reload.
        Services.AddSingleton(FlagMock(enabled: true).Object);
        _customerSession
            .Setup(s => s.InitializeAsync())
            .Callback(() =>
            {
                // The real CustomerSessionState.InitializeAsync flips the session and
                // raises OnChange (NotifyStateChanged); the mock replicates both.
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
        Assert.Equal("/", enterPos.GetAttribute("href"));
        Assert.Empty(cut.FindAll("a[href=\"/login\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"header-customer-name\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"header-sign-out\"]"));

        // Footer parity: "Entrar al POS" replaces the login link there too.
        Assert.NotEmpty(cut.FindAll("[data-testid=\"footer-enter-pos\"]"));
        Assert.Empty(cut.FindAll("footer a[href=\"/login\"]"));
    }

    [Fact]
    public void StaffSession_MobileDrawer_ShowsEnterPos_HidesLoginLink()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);
        SetupStaffAuthenticated();

        var cut = Render<PublicLayout>();
        cut.Find("button[aria-label=\"Abrir menú\"]").Click();

        var drawer = ".fixed.inset-0.z-50";
        Assert.NotEmpty(cut.FindAll("[data-testid=\"drawer-enter-pos\"]"));
        Assert.Empty(cut.FindAll($"{drawer} a[href=\"/login\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"drawer-customer-name\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"drawer-sign-out\"]"));
    }

    [Fact]
    public void StaffSession_TakesPrecedenceOverCustomerSession()
    {
        // Exactly one identity affordance: with both sessions established the staff
        // destination wins and the customer menu is not shown (the customer routes
        // remain reachable at their own URLs).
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
        // Same reactive contract as the customer session: a staff session that
        // establishes (or restores) after the header rendered flips it via OnChange.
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
        // Guard the precedence chain from the customer side: losing the customer
        // session with no staff session must reveal the anonymous affordance.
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
