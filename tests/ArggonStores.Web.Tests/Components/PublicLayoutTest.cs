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
        // containers start anonymous so the header renders "Iniciar sesión".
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

    // Opening the drawer now drives the shared modal protocol (js/modalDialog.js):
    // every test that opens it must plan the module (ManagerLayoutTest precedent).
    private void SetupModalModule() => JSInterop.SetupModule("./js/modalDialog.js");

    private const string DrawerToggle = "[data-testid='public-drawer-toggle']";
    private const string DrawerBackdrop = "[data-testid='public-drawer-backdrop']";
    private const string DrawerPanel = "#public-mobile-nav";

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

    /// <summary>
    /// QA #1299 (200% text zoom): the brand wraps at the word boundary instead of being clipped
    /// with an ellipsis, and the header can grow rather than cut it.
    /// </summary>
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

        // Both "Cerrar sesión" buttons (header and drawer) call LogoutAsync, which
        // revokes the refresh cookie. SignOut() only drops memory and a reload
        // would restore the session.
        _customerSession.Verify(s => s.LogoutAsync(It.IsAny<CancellationToken>()), Times.Once);
        _customerSession.Verify(s => s.SignOut(), Times.Never);

        // Real CustomerSessionState raises OnChange from LogoutAsync (via SignOut);
        // simulate that the state flipped back to guest and the header re-rendered.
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
        Assert.NotEmpty(cut.FindAll("footer a[href=\"/acuerdo\"]"));
        Assert.NotEmpty(cut.FindAll("footer a[href=\"/dpa\"]"));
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
        Assert.Equal("/pos", enterPos.GetAttribute("href"));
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
        SetupModalModule();

        var cut = Render<PublicLayout>();
        cut.Find(DrawerToggle).Click();

        var drawer = ".fixed.inset-0.z-50";
        Assert.NotEmpty(cut.FindAll("[data-testid=\"drawer-enter-pos\"]"));
        Assert.Empty(cut.FindAll($"{drawer} a[href=\"/login\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"drawer-customer-name\"]"));
        Assert.Empty(cut.FindAll("[data-testid=\"drawer-sign-out\"]"));
    }

    // ── Mobile drawer dialog semantics — PR #568 pattern (ManagerLayout PR #564) ──
    //
    // While open the menu overlays the page behind a blocking backdrop, so it
    // follows the ARIA APG dialog pattern: the toggle is its disclosure control,
    // focus moves in on open and returns to the toggle on every close path via
    // the shared js/modalDialog.js protocol. Unlike the manager/POS drawers this
    // menu unmounts when closed (after the 280 ms out-animation), so "semantics
    // dropped" is pinned as the panel leaving the tree; the release itself runs
    // at close start, while the panel is still mounted and the element reference
    // is live. Escape has no keyboard-shortcut registry here — it arrives through
    // the protocol's document-level listener ([JSInvokable] OnEscape), so the
    // close-path test invokes that seam directly (ModalDialogTest precedent).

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

        // Focus move-in/restore is the JS seam's job: activation exactly once,
        // nothing released while the menu stays open.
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

        // The 280 ms out-animation runs before the menu unmounts; the protocol
        // was released at close start, while the panel was still mounted.
        cut.WaitForAssertion(() =>
        {
            Assert.Equal("false", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
            Assert.Empty(cut.FindAll(DrawerPanel));
            Assert.Empty(cut.FindAll(DrawerBackdrop));
        });

        // deactivateDialog returns focus to the toggle (js/modalDialog.js).
        module.VerifyInvoke("activateDialog", 1);
        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public async Task Drawer_CloseThenReopenMidAnimation_StaysOpenAfterStaleContinuationFires()
    {
        // task-publiclayout-close-reopen-race: CloseMenu's 280 ms continuation
        // used to clear _menuOpen unconditionally, so a reopen during the
        // out-animation was closed again ~280 ms after the close started. The
        // close must only clear the state it started with: the reopen bumps
        // the menu generation and the stale continuation becomes a no-op.
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();
        cut.Find(DrawerToggle).Click(); // open
        cut.Find(DrawerToggle).Click(); // close — its continuation is now pending
        cut.Find(DrawerToggle).Click(); // reopen within the animation window

        // The user changed their mind: the menu is open again immediately...
        Assert.Equal("true", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
        Assert.NotEmpty(cut.FindAll(DrawerPanel));
        Assert.NotEmpty(cut.FindAll(DrawerBackdrop));

        // ...and it stays open: outlive the stale continuation (~280 ms after
        // the close started) and re-assert the reopened state survives.
        await Task.Delay(500);
        Assert.Equal("true", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
        Assert.NotEmpty(cut.FindAll(DrawerPanel));
        Assert.NotEmpty(cut.FindAll(DrawerBackdrop));

        // The protocol tracks the same story: one deactivate (close start) and
        // two activations (first open + reopen) — no extra release from the
        // stale continuation.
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
        // Navigation links close the menu too: the release path returns focus to
        // the toggle through modalDialog.js.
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

        // The document-level Escape listener of modalDialog.js calls back into
        // [JSInvokable] OnEscape — closes the menu no matter where focus rests.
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
