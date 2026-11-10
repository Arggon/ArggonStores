using ArggonStores.Web.Tests.Common;
using ArggonStores.Web.Layouts;
using ArggonStores.Web.Services.Abstractions;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class ManagerLayoutTest : BunitContext
{
    private const string Subdomain = "mi-tienda";
    private readonly Guid _storeId = Guid.NewGuid();

    private KeyBinding? _escapeBinding;
    private int _escapePriority;
    private Func<bool>? _escapeCanExecute;
    private Func<KeyboardEventArgs, Task>? _escapeHandler;

    // Shared with the logout-redirect tests (task-remote-logout-stale-shell): the
    // flag backs the IsAuthenticated getter so a test can flip the session the way
    // AuthState.HandleRemoteLogoutAsync does (clear, then fire OnChange).
    private Mock<IAuthState> _auth = null!;
    private bool _authIsAuthenticated = true;

    public ManagerLayoutTest()
    {
        // Loose like ModalDialogTest: the drawer tests plan ./js/modalDialog.js
        // and assert against the recorded invocations; everything else never
        // touches JS, so looser only ever widens what bUnit tolerates.
        JSInterop.Mode = JSRuntimeMode.Loose;
        Receptor = Services.AddReceptorBillingFakes();
    }

    private FakeReceptorBillingClient Receptor { get; }

    private Mock<IKeyboardShortcutService> KeyboardMock()
    {
        var keyboard = new Mock<IKeyboardShortcutService>();
        keyboard
            .Setup(k => k.StartListeningAsync(It.IsAny<KeyboardScope>()))
            .Returns(Task.CompletedTask);
        keyboard
            .Setup(k => k.StopListeningAsync(It.IsAny<KeyboardScope>()))
            .Returns(Task.CompletedTask);
        keyboard
            .Setup(k => k.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>>()))
            .Callback<KeyBinding, Func<KeyboardEventArgs, Task>, int, Func<bool>>(
                (binding, handler, priority, canExecute) =>
                {
                    if (binding.Key != "Escape") return;
                    _escapeBinding = binding;
                    _escapeHandler = handler;
                    _escapePriority = priority;
                    _escapeCanExecute = canExecute;
                })
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        return keyboard;
    }


    private static Mock<IStoreAccessState> StoreAccessMock(
        bool showBanner = false,
        string status = "Active",
        string? accessMode = null,
        bool canCreatePosSale = true,
        bool canBrowseStorefront = true,
        bool canMutateCatalog = true,
        bool canUseBilling = true,
        bool canExport = true,
        bool subscriptionsEnabled = true,
        string bannerText = "",
        string bannerIcon = "info",
        string bannerSeverity = "warning",
        string bannerRole = "status")
    {
        var access = new Mock<IStoreAccessState>();
        access.SetupGet(a => a.Loaded).Returns(true);
        access.SetupGet(a => a.SubscriptionsEnabled).Returns(subscriptionsEnabled);
        access.SetupGet(a => a.Status).Returns(status);
        access.SetupGet(a => a.AccessMode).Returns(accessMode);
        access.SetupGet(a => a.CanMutateCatalog).Returns(canMutateCatalog);
        access.SetupGet(a => a.CanCreatePosSale).Returns(canCreatePosSale);
        access.SetupGet(a => a.CanStaffCashierLogin).Returns(canCreatePosSale);
        access.SetupGet(a => a.CanBrowseStorefront).Returns(canBrowseStorefront);
        access.SetupGet(a => a.CanUseBilling).Returns(canUseBilling);
        access.SetupGet(a => a.CanExport).Returns(canExport);
        access.SetupGet(a => a.ShowAccessBanner).Returns(showBanner);
        access.SetupGet(a => a.BannerText).Returns(bannerText);
        access.SetupGet(a => a.BannerIcon).Returns(bannerIcon);
        access.SetupGet(a => a.BannerSeverity).Returns(bannerSeverity);
        access.SetupGet(a => a.BannerRole).Returns(bannerRole);
        access.SetupGet(a => a.BillingCtaHref).Returns("/inventory/subscription");
        access.SetupGet(a => a.BillingCtaLabel).Returns("Ir a Facturación");
        access.Setup(a => a.EnsureLoadedAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        access.Setup(a => a.RefreshAfterAccessDeniedAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        return access;
    }

    private Mock<IAuthState> AuthMock()
    {
        _authIsAuthenticated = true;
        _auth = new Mock<IAuthState>();
        _auth.SetupGet(a => a.IsAuthenticated).Returns(() => _authIsAuthenticated);
        _auth.SetupGet(a => a.IsManager).Returns(true);
        _auth.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        _auth.SetupGet(a => a.User).Returns(() => _authIsAuthenticated
            ? new UserDto { Username = "gerente", FullName = "Gerente Test" }
            : null);
        _auth.Setup(a => a.InitializeAsync()).Returns(Task.CompletedTask);
        return _auth;
    }

    private static Mock<IStoreCrudService> StoreMock(string? subdomain)
    {
        var store = new Mock<IStoreCrudService>();
        var data = subdomain is null
            ? null
            : new StoreDto { Id = Guid.NewGuid(), Name = "Test Store", Subdomain = subdomain };
        store
            .Setup(s => s.GetStoreAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StoreDto>(data, isLoading: false, isError: false, error: null, isStale: false));
        return store;
    }

    private static Mock<IBarcodeScanService> BarcodeMock()
    {
        var barcode = new Mock<IBarcodeScanService>();
        barcode.Setup(b => b.StartListeningAsync(It.IsAny<int>(), It.IsAny<int>())).Returns(Task.CompletedTask);
        barcode.Setup(b => b.StopListeningAsync()).Returns(Task.CompletedTask);
        return barcode;
    }

    private static Mock<IFeatureFlags> FlagMock(bool enabled)
    {
        var flags = new Mock<IFeatureFlags>();
        flags.SetupGet(x => x.IsMarketplaceEnabled).Returns(enabled);
        return flags;
    }

    [Fact]
    public void MarketplaceEnabled_WithSubdomain_RendersVerEcommerceLink()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: true).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock().Object);

        var cut = Render<ManagerLayout>();

        var link = Assert.Single(cut.FindAll($"a[href=\"/marketplace/stores/{Subdomain}\"]"));
        Assert.Contains("Ver tienda online", link.TextContent);
    }

    [Fact]
    public void MarketplaceDisabled_WithSubdomain_OmitsLink_AndRendersWithoutRedirect()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock().Object);

        var cut = Render<ManagerLayout>();

        Assert.Empty(cut.FindAll("a[href*=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/pos\"]"));
        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
    }

    [Fact]
    public void MarketplaceEnabled_WithoutSubdomain_OmitsVerEcommerceLink()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(null).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: true).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock().Object);

        var cut = Render<ManagerLayout>();

        Assert.Empty(cut.FindAll("a[href*=\"/marketplace\"]"));
        Assert.DoesNotContain("Ver tienda online", cut.Markup);
        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
    }

    // bug-managerlayout-crashes-on-getstoreasync-failure: a thrown error from
    // GetStoreAsync (network/API failure) must not crash the layout — it degrades
    // to a hidden link plus a retry chip (spec-inventory-ecommerce-link-057).
    private Mock<IStoreCrudService> ThrowingStoreMock()
    {
        var store = new Mock<IStoreCrudService>();
        store
            .Setup(s => s.GetStoreAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("API unreachable"));
        return store;
    }

    [Fact]
    public void GetStoreAsyncThrows_LayoutStillRenders_WithRetryChipAndNoLink()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(ThrowingStoreMock().Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: true).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock().Object);

        var cut = Render<ManagerLayout>();

        // Layout body still renders (no crash), link stays hidden, retry chip shown.
        Assert.NotEmpty(cut.FindAll("#layout-manager"));
        Assert.Empty(cut.FindAll("a[href*=\"/marketplace\"]"));
        var retry = Assert.Single(cut.FindAll("[data-testid='store-subdomain-retry']"));
        Assert.Contains("Ecommerce no disponible", retry.TextContent);
        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
    }

    [Fact]
    public async Task RetryChip_Click_RecoversAndShowsVerEcommerceLink()
    {
        var store = new Mock<IStoreCrudService>();
        store
            .SetupSequence(s => s.GetStoreAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("API unreachable"))
            .ReturnsAsync(new QueryResult<StoreDto>(
                new StoreDto { Id = Guid.NewGuid(), Name = "Test Store", Subdomain = Subdomain },
                isLoading: false, isError: false, error: null, isStale: false));

        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(store.Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: true).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock().Object);

        var cut = Render<ManagerLayout>();

        Assert.NotEmpty(cut.FindAll("[data-testid='store-subdomain-retry']"));
        Assert.Empty(cut.FindAll("a[href*=\"/marketplace\"]"));

        cut.Find("[data-testid='store-subdomain-retry']").Click();

        // Retry re-invokes the same load path and recovers: chip gone, link shown.
        Assert.Empty(cut.FindAll("[data-testid='store-subdomain-retry']"));
        var link = Assert.Single(cut.FindAll($"a[href=\"/marketplace/stores/{Subdomain}\"]"));
        Assert.Contains("Ver tienda online", link.TextContent);
        store.Verify(s => s.GetStoreAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    // bug-manager-keyboard-listeners-missing: manager pages need the keyboard
    // listener to reach registry Escape bindings (dialogs, receipt), but only in
    // the Escape-only scope — Ctrl+P/L/K and arrow/Delete must stay with the
    // browser on manager routes.
    private void RegisterServices(Mock<IKeyboardShortcutService> keyboard)
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: true).Object);
        Services.AddSingleton(keyboard.Object);
        Services.AddSingleton(StoreAccessMock().Object);
    }

    [Fact]
    public void FirstRender_StartsKeyboardListener_InEscapeOnlyScope()
    {
        var keyboard = KeyboardMock();
        RegisterServices(keyboard);

        Render<ManagerLayout>();

        keyboard.Verify(k => k.StartListeningAsync(KeyboardScope.EscapeOnly), Times.Once);
        keyboard.Verify(k => k.StartListeningAsync(KeyboardScope.Pos), Times.Never);
    }

    [Fact]
    public async Task Dispose_StopsKeyboardListener_InEscapeOnlyScope()
    {
        var keyboard = KeyboardMock();
        RegisterServices(keyboard);

        var cut = Render<ManagerLayout>();
        await cut.Instance.DisposeAsync();

        keyboard.Verify(k => k.StopListeningAsync(KeyboardScope.EscapeOnly), Times.Once);
    }

    // Same binding as PosLayout: the mobile sidebar closes on Escape no matter
    // where focus rests.
    [Fact]
    public async Task MobileSidebar_EscapeBinding_ClosesSidebar()
    {
        var keyboard = KeyboardMock();
        RegisterServices(keyboard);
        JSInterop.SetupModule("./js/modalDialog.js");

        var cut = Render<ManagerLayout>();

        Assert.Equal("Escape", _escapeBinding!.Key);
        Assert.Equal(10, _escapePriority);
        Assert.False(_escapeCanExecute!());

        cut.Find(DrawerToggle).Click();
        Assert.True(_escapeCanExecute!());
        Assert.Contains("translate-x-0", cut.Find("aside").ClassName);

        await cut.InvokeAsync(() => _escapeHandler!(new KeyboardEventArgs { Key = "Escape" }));

        cut.WaitForAssertion(() =>
            Assert.Contains("-translate-x-full", cut.Find("aside").ClassName));
    }

    // bug-manager-mobile-drawer-semantics: the drawer is modal on phones (it
    // overlays the page behind a blocking backdrop), so while open it follows
    // the ARIA APG dialog pattern; the toggle is its disclosure control. Focus
    // moves in / returns through the shared js/modalDialog.js protocol — the
    // aside must stay mounted (it is the static md+ sidebar), so the layout
    // drives activate/deactivate directly instead of via the ModalDialog
    // component.
    private const string DrawerToggle = "[data-testid='manager-drawer-toggle']";

    // bug #717: the drawer/static switch is a container query on #layout-manager
    // (@3xl = 48rem, resolved against the live root font size), not the md media
    // query, so at 200% text the 15rem sidebar collapses into the drawer at 768px.
    [Fact]
    public void Sidebar_StaticSwitch_IsContainerQuery_NotViewportMediaQuery()
    {
        RegisterServices(KeyboardMock());

        var cut = Render<ManagerLayout>();

        Assert.Contains("@container", cut.Find("#layout-manager").ClassList);
        var aside = cut.Find("#manager-mobile-nav").ClassList;
        Assert.Contains("@3xl:static", aside);
        Assert.Contains("@3xl:translate-x-0", aside);
        Assert.Contains("@3xl:top-0", aside);
        Assert.Contains("fixed", aside);
        Assert.DoesNotContain(aside, c => c.StartsWith("md:"));
        var toggle = cut.Find(DrawerToggle).ClassList;
        Assert.Contains("@3xl:hidden", toggle);
        Assert.DoesNotContain("md:hidden", toggle);
    }

    // #718 round 2 P2: w-60 (15rem) is 480px at 200% text and overflowed a 360px
    // viewport; the drawer is capped at 85vw.
    [Fact]
    public void Drawer_Width_IsCappedToViewport()
    {
        RegisterServices(KeyboardMock());

        var cut = Render<ManagerLayout>();

        var aside = cut.Find("#manager-mobile-nav").ClassList;
        Assert.Contains("w-[min(15rem,85vw)]", aside);
        Assert.DoesNotContain("w-60", aside);
    }

    [Fact]
    public void Drawer_Closed_ToggleCollapsed_NoDialogSemantics_NoBackdrop()
    {
        RegisterServices(KeyboardMock());

        var cut = Render<ManagerLayout>();

        var toggle = cut.Find(DrawerToggle);
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        Assert.Equal("manager-mobile-nav", toggle.GetAttribute("aria-controls"));
        Assert.Equal("Menú de navegación", toggle.GetAttribute("aria-label"));

        var aside = cut.Find("#manager-mobile-nav");
        Assert.Null(aside.GetAttribute("role"));
        Assert.Null(aside.GetAttribute("aria-modal"));
        Assert.Empty(cut.FindAll("[data-testid='manager-drawer-backdrop']"));
    }

    [Fact]
    public void Drawer_Open_ToggleExpanded_DialogSemantics_AndModalProtocolActivated()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices(KeyboardMock());

        var cut = Render<ManagerLayout>();
        cut.Find(DrawerToggle).Click();

        Assert.Equal("true", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));

        var aside = cut.Find("#manager-mobile-nav");
        Assert.Equal("dialog", aside.GetAttribute("role"));
        Assert.Equal("true", aside.GetAttribute("aria-modal"));
        Assert.Equal("-1", aside.GetAttribute("tabindex"));
        Assert.Equal("Menú de navegación", aside.GetAttribute("aria-label"));

        var backdrop = cut.Find("[data-testid='manager-drawer-backdrop']");
        Assert.Equal("true", backdrop.GetAttribute("aria-hidden"));

        // Focus move-in/restore is the JS seam's job: activation exactly once,
        // nothing released while the drawer stays open.
        module.VerifyInvoke("activateDialog", 1);
        JSInterop.VerifyNotInvoke("deactivateDialog");
    }

    [Fact]
    public void Drawer_ToggleClosed_DialogSemanticsDropped_AndProtocolReleased()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices(KeyboardMock());

        var cut = Render<ManagerLayout>();
        cut.Find(DrawerToggle).Click();
        cut.Find(DrawerToggle).Click();

        Assert.Equal("false", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
        var aside = cut.Find("#manager-mobile-nav");
        Assert.Null(aside.GetAttribute("role"));
        Assert.Null(aside.GetAttribute("aria-modal"));
        Assert.Empty(cut.FindAll("[data-testid='manager-drawer-backdrop']"));

        // deactivateDialog returns focus to the toggle (js/modalDialog.js).
        module.VerifyInvoke("activateDialog", 1);
        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public void Drawer_BackdropClick_Closes_AndReleasesProtocol()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices(KeyboardMock());

        var cut = Render<ManagerLayout>();
        cut.Find(DrawerToggle).Click();
        cut.Find("[data-testid='manager-drawer-backdrop']").Click();

        Assert.Equal("false", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
        Assert.Null(cut.Find("#manager-mobile-nav").GetAttribute("role"));
        Assert.Empty(cut.FindAll("[data-testid='manager-drawer-backdrop']"));
        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public async Task Drawer_EscapeClose_ReleasesProtocol()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices(KeyboardMock());

        var cut = Render<ManagerLayout>();
        cut.Find(DrawerToggle).Click();
        Assert.True(_escapeCanExecute!());

        await cut.InvokeAsync(() => _escapeHandler!(new KeyboardEventArgs { Key = "Escape" }));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("false", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
            Assert.Null(cut.Find("#manager-mobile-nav").GetAttribute("role"));
        });
        // Escape closes via the registry binding (keyboard-navigation-060); the
        // release path returns focus to the toggle through modalDialog.js.
        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public async Task Drawer_Open_Dispose_ReleasesProtocol()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices(KeyboardMock());

        var cut = Render<ManagerLayout>();
        cut.Find(DrawerToggle).Click();
        module.VerifyInvoke("activateDialog", 1);

        await cut.Instance.DisposeAsync();

        module.VerifyInvoke("deactivateDialog", 1);
    }

    // task-remote-logout-stale-shell: the sibling tab logged out — its AuthState
    // broadcast "logged-out", this tab's AuthState.HandleRemoteLogoutAsync cleared
    // the container (IsAuthenticated false) and fired OnChange. The layout is the
    // navigation half: it must land on login exactly like a local logout instead
    // of re-rendering the authed shell with a dead session. The authenticated
    // check comes first, so the cleared session routes to login — never to the
    // !IsManager Home fallback.
    [Fact]
    public async Task RemoteLogout_ClearsAuthedShell_AndNavigatesReceivingTabToLoginOnce()
    {
        RegisterServices(KeyboardMock());
        var cut = Render<ManagerLayout>();
        Assert.Contains("Gerente Test", cut.Markup);

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        Assert.Empty(nav.History);

        _authIsAuthenticated = false;
        await cut.InvokeAsync(() => _auth.Raise(a => a.OnChange += null));

        var navigation = Assert.Single(nav.History);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Login, navigation.Uri);
        // No stale authed shell: the manager identity block clears with the
        // session (the chrome itself re-renders before the redirect lands).
        Assert.DoesNotContain("Gerente Test", cut.Markup);
    }

    // The same landing state through the local logout click: AuthState.Logout()
    // fires OnChange (which redirects) AND the layout's Logout() redirects
    // defensively — the guard must collapse both into exactly one navigation.
    [Fact]
    public async Task LocalLogout_FiresOnChangeAndDefensiveRedirect_NavigatesToLoginExactlyOnce()
    {
        RegisterServices(KeyboardMock());
        var cut = Render<ManagerLayout>();
        _auth.Setup(a => a.Logout()).Returns(Task.CompletedTask);

        _authIsAuthenticated = false;
        await cut.InvokeAsync(() => cut.Find("button[title='Cerrar sesión']").Click());

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        var navigation = Assert.Single(nav.History);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Login, navigation.Uri);
        _auth.Verify(a => a.Logout(), Times.Once);
    }

    // Every state change routes through the same handler (the old subscription was
    // bare StateHasChanged): an authenticated OnChange — e.g. a proactive token
    // refresh — must keep the shell where it is.
    [Fact]
    public async Task AuthStateChanged_WhileAuthenticated_DoesNotNavigate()
    {
        RegisterServices(KeyboardMock());
        var cut = Render<ManagerLayout>();

        await cut.InvokeAsync(() => _auth.Raise(a => a.OnChange += null));

        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
        Assert.Contains("Gerente Test", cut.Markup);
    }

    [Fact]
    public void HeaderAndSidebar_ShowTheSameDisplayName()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: true).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock().Object);

        var cut = Render<ManagerLayout>();

        // Header used FullName while the sidebar used Username ("Default User" vs "demo").
        Assert.Equal(2, cut.FindAll("p").Count(p => p.TextContent.Trim() == "Gerente Test"));
        Assert.DoesNotContain(cut.FindAll("p"), p => p.TextContent.Trim() == "gerente");
    }

    [Fact]
    public void T_ui_1_Suspended_Banner_HasIconCtaErrorChromeAndAlertRole()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock(
            showBanner: true,
            status: "Suspended",
            canCreatePosSale: false,
            canBrowseStorefront: false,
            canMutateCatalog: false,
            bannerText: "Tu tienda está suspendida: no está visible para compradores.",
            bannerIcon: "block",
            bannerSeverity: "error",
            bannerRole: "alert").Object);

        var cut = Render<ManagerLayout>();
        var banner = cut.Find("[data-testid='store-access-banner']");
        Assert.Equal("alert", banner.GetAttribute("role"));
        Assert.Equal("error", banner.GetAttribute("data-severity"));
        Assert.Contains("bg-error-container", banner.ClassName!);
        Assert.Equal("block", cut.Find("[data-testid='store-access-banner-icon']").TextContent.Trim());
        var cta = cut.Find("[data-testid='store-access-banner-cta']");
        Assert.Equal("/inventory/subscription", cta.GetAttribute("href"));
        Assert.Contains("Ir a Facturación", cta.TextContent);
        Assert.Empty(cut.FindAll("[data-testid='manager-pos-link']"));
        Assert.Contains(cut.FindAll("nav .cursor-not-allowed"), el => el.TextContent.Contains("Inventario"));
        Assert.Contains(cut.FindAll("nav .cursor-not-allowed"), el => el.TextContent.Contains("Caja"));
        // #1020 Mi suscripción stays reachable under Suspended (CanUseBilling).
        Assert.Contains(cut.FindAll("nav a"), el => el.TextContent.Contains("Mi suscripción"));
        Assert.DoesNotContain(cut.FindAll("nav .cursor-not-allowed"), el => el.TextContent.Contains("Mi suscripción"));
        // #1023 Exportar datos stays reachable under Suspended (CanExport).
        Assert.Contains(cut.FindAll("nav a"), el => el.TextContent.Contains("Exportar datos"));
        Assert.DoesNotContain(cut.FindAll("nav .cursor-not-allowed"), el => el.TextContent.Contains("Exportar datos"));
    }

    [Fact]
    public void T_ui_2_PastDue_SoftBanner_KeepsPosLink()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock(
            showBanner: true,
            status: "PastDue",
            canCreatePosSale: true,
            canBrowseStorefront: true,
            bannerText: "Hay un pago pendiente — regularizá antes de que se restrinja el acceso.",
            bannerIcon: "warning",
            bannerSeverity: "warning",
            bannerRole: "status").Object);

        var cut = Render<ManagerLayout>();
        var banner = cut.Find("[data-testid='store-access-banner']");
        Assert.Equal("status", banner.GetAttribute("role"));
        Assert.Contains("bg-warning-container", banner.ClassName!);
        Assert.Single(cut.FindAll("[data-testid='manager-pos-link']"));
    }

    // ---- 973 S2c: dedicated access-UI matrix (T-ui-1 / T-ui-2) ----
    // S2c closes the T-ui coverage gaps from design-973-slice-2 §10: T-ui-1 for
    // ReadOnly and BillingOnly (only Suspended existed), and T-ui-2 for the POS
    // link hidden whenever POS create is denied (the PastDue case above is the
    // positive control that keeps it).

    [Fact]
    public void T_ui_1_ReadOnly_Banner_HasLockCtaAndKeepsCatalogRead()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock(
            showBanner: true,
            status: "ReadOnly",
            canCreatePosSale: false,
            canBrowseStorefront: true,
            canMutateCatalog: false,
            bannerText: "Tu tienda está en solo lectura — regularizá el pago para volver a editar.",
            bannerIcon: "lock",
            bannerSeverity: "error",
            bannerRole: "status").Object);

        var cut = Render<ManagerLayout>();

        var banner = cut.Find("[data-testid='store-access-banner']");
        Assert.Equal("status", banner.GetAttribute("role"));
        Assert.Equal("error", banner.GetAttribute("data-severity"));
        Assert.Contains("bg-error-container", banner.ClassName!);
        Assert.Equal("lock", cut.Find("[data-testid='store-access-banner-icon']").TextContent.Trim());
        var cta = cut.Find("[data-testid='store-access-banner-cta']");
        Assert.Equal("/inventory/subscription", cta.GetAttribute("href"));
        Assert.Contains("Ir a Facturación", cta.TextContent);

        // POS create denied: no POS shortcut.
        Assert.Empty(cut.FindAll("[data-testid='manager-pos-link']"));

        // ReadOnly keeps catalog read (nav link) while POS/cash writes are disabled.
        Assert.Contains(cut.FindAll("nav a"), el => el.TextContent.Contains("Inventario"));
        Assert.Contains(cut.FindAll("nav .cursor-not-allowed"), el => el.TextContent.Contains("Caja"));

        // Recovery + data export stay reachable (banner CTA aside).
        Assert.Contains(cut.FindAll("nav a"), el => el.TextContent.Contains("Mi suscripción"));
        Assert.Contains(cut.FindAll("nav a"), el => el.TextContent.Contains("Exportar datos"));
    }

    [Fact]
    public void T_ui_1_BillingOnly_Banner_HasWarningChromeAndKeepsBilling()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock(
            showBanner: true,
            status: "AwaitingPaymentMethod",
            accessMode: "BillingOnly",
            canCreatePosSale: false,
            canBrowseStorefront: false,
            canMutateCatalog: false,
            bannerText: "Tu tienda está en solo facturación, soporte y exportación hasta verificar el primer cobro.",
            bannerIcon: "warning",
            bannerSeverity: "warning",
            bannerRole: "status").Object);

        var cut = Render<ManagerLayout>();

        var banner = cut.Find("[data-testid='store-access-banner']");
        Assert.Equal("status", banner.GetAttribute("role"));
        Assert.Equal("warning", banner.GetAttribute("data-severity"));
        Assert.Contains("bg-warning-container", banner.ClassName!);
        Assert.Equal("warning", cut.Find("[data-testid='store-access-banner-icon']").TextContent.Trim());
        Assert.Equal("/inventory/subscription", cut.Find("[data-testid='store-access-banner-cta']").GetAttribute("href"));

        // BillingOnly: no POS shortcut and catalog/ops nav entries are disabled.
        Assert.Empty(cut.FindAll("[data-testid='manager-pos-link']"));
        Assert.Contains(cut.FindAll("nav .cursor-not-allowed"), el => el.TextContent.Contains("Inventario"));
        Assert.Contains(cut.FindAll("nav .cursor-not-allowed"), el => el.TextContent.Contains("Pedidos"));
        Assert.DoesNotContain(cut.FindAll("nav a"), el => el.TextContent.Contains("Inventario"));

        // Billing + export stay reachable for recovery.
        Assert.Contains(cut.FindAll("nav a"), el => el.TextContent.Contains("Mi suscripción"));
        Assert.Contains(cut.FindAll("nav a"), el => el.TextContent.Contains("Exportar datos"));
    }

    [Fact]
    public void T_ui_2_PosLink_Hidden_WhenPosCreateDenied()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock(
            status: "Suspended",
            canCreatePosSale: false,
            canBrowseStorefront: false,
            canMutateCatalog: false).Object);

        var cut = Render<ManagerLayout>();

        Assert.Empty(cut.FindAll("[data-testid='manager-pos-link']"));
    }

    [Fact]
    public void T_1067_MiSuscripcion_Hidden_WhenSubscriptionsDisabled()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock(
            subscriptionsEnabled: false,
            canUseBilling: true).Object);

        var cut = Render<ManagerLayout>();
        Assert.DoesNotContain(cut.FindAll("nav a"), el => el.TextContent.Contains("Mi suscripción"));
        Assert.DoesNotContain(cut.FindAll("nav .cursor-not-allowed"), el => el.TextContent.Contains("Mi suscripción"));
    }

    [Fact]
    public void T_1067_MiSuscripcion_Listed_WhenSubscriptionsEnabled()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock(
            subscriptionsEnabled: true,
            canUseBilling: true).Object);

        var cut = Render<ManagerLayout>();
        Assert.Contains(cut.FindAll("nav a"), el => el.TextContent.Contains("Mi suscripción"));
    }
    // task-974-receptor-doc-required AC-13: fail-closed invoice banner, never stacked with the access banner.
    [Fact]
    public void ReceptorFailure_NoAccessBanner_ShowsReceptorBanner()
    {
        Receptor.Profile = () => ReceptorLoad<ArggonStores.Shared.Billing.ReceptorProfileDto>.Ok(FakeReceptorBillingClient.EmptyProfile(failure: true));
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock(showBanner: false).Object);

        var cut = Render<ManagerLayout>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='receptor-layout-banner']")));
        var banner = cut.Find("[data-testid='receptor-layout-banner']");
        Assert.Contains(ArggonStores.Web.Components.Billing.ReceptorCopy.LayoutBanner, banner.TextContent);
        var cta = cut.Find("[data-testid='receptor-layout-banner-cta']");
        Assert.Equal("/inventory/subscription#receptor-billing", cta.GetAttribute("href"));
        Assert.Equal(ArggonStores.Web.Components.Billing.ReceptorCopy.LayoutBannerCta, cta.TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-testid='store-access-banner']"));
        Assert.DoesNotContain("RECEIVER", banner.TextContent);
    }

    [Fact]
    public void ReceptorFailure_WithAccessBanner_OnlyAccessBanner()
    {
        Receptor.Profile = () => ReceptorLoad<ArggonStores.Shared.Billing.ReceptorProfileDto>.Ok(FakeReceptorBillingClient.EmptyProfile(failure: true));
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock(showBanner: true, status: "PastDue", bannerText: "Hay un pago pendiente.").Object);

        var cut = Render<ManagerLayout>();

        Assert.NotNull(cut.Find("[data-testid='store-access-banner']"));
        Assert.Empty(cut.FindAll("[data-testid='receptor-layout-banner']"));
    }

    [Fact]
    public void ReceptorComplete_NoReceptorBanner()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock(showBanner: false).Object);

        var cut = Render<ManagerLayout>();

        Assert.Empty(cut.FindAll("[data-testid='receptor-layout-banner']"));
    }

    [Fact]
    public void ReceptorComplete_OutOfWindowInvoice_NoReceptorBanner()
    {
        // Designer N1 / AC-13: a complete save with only an OUTSIDE_CBTEFCH_WINDOW
        // hook leaves HasPendingReceptorFailure=false, so the layout banner stays hidden.
        Receptor.Profile = () => ReceptorLoad<ArggonStores.Shared.Billing.ReceptorProfileDto>.Ok(
            FakeReceptorBillingClient.CompleteProfile(failure: false, requeue: true));
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock(showBanner: false).Object);

        var cut = Render<ManagerLayout>();

        Assert.Empty(cut.FindAll("[data-testid='receptor-layout-banner']"));
    }

    [Fact]
    public void ReceptorFailure_HiddenOnInventorySubscriptionPage()
    {
        Receptor.Profile = () => ReceptorLoad<ArggonStores.Shared.Billing.ReceptorProfileDto>.Ok(
            FakeReceptorBillingClient.EmptyProfile(failure: true));
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);
        Services.AddSingleton(StoreAccessMock(showBanner: false).Object);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/inventory/subscription");

        var cut = Render<ManagerLayout>();

        Assert.Empty(cut.FindAll("[data-testid='receptor-layout-banner']"));
    }
}

