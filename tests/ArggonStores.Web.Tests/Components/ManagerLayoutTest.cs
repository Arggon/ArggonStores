using ArggonStores.Web.Layouts;
using ArggonStores.Web.Services.Abstractions;
using Bunit.TestDoubles;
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

    public ManagerLayoutTest()
    {
        // Loose like ModalDialogTest: the drawer tests plan ./js/modalDialog.js
        // and assert against the recorded invocations; everything else never
        // touches JS, so looser only ever widens what bUnit tolerates.
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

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

    private Mock<IAuthState> AuthMock()
    {
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.IsAuthenticated).Returns(true);
        auth.SetupGet(a => a.IsManager).Returns(true);
        auth.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        auth.SetupGet(a => a.User).Returns(new UserDto { Username = "gerente", FullName = "Gerente Test" });
        auth.Setup(a => a.InitializeAsync()).Returns(Task.CompletedTask);
        return auth;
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

        var cut = Render<ManagerLayout>();

        var link = Assert.Single(cut.FindAll($"a[href=\"/marketplace/stores/{Subdomain}\"]"));
        Assert.Contains("Ver Ecommerce", link.TextContent);
    }

    [Fact]
    public void MarketplaceDisabled_WithSubdomain_OmitsLink_AndRendersWithoutRedirect()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);
        Services.AddSingleton(KeyboardMock().Object);

        var cut = Render<ManagerLayout>();

        Assert.Empty(cut.FindAll("a[href*=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/\"]"));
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

        var cut = Render<ManagerLayout>();

        Assert.Empty(cut.FindAll("a[href*=\"/marketplace\"]"));
        Assert.DoesNotContain("Ver Ecommerce", cut.Markup);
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

        var cut = Render<ManagerLayout>();

        Assert.NotEmpty(cut.FindAll("[data-testid='store-subdomain-retry']"));
        Assert.Empty(cut.FindAll("a[href*=\"/marketplace\"]"));

        cut.Find("[data-testid='store-subdomain-retry']").Click();

        // Retry re-invokes the same load path and recovers: chip gone, link shown.
        Assert.Empty(cut.FindAll("[data-testid='store-subdomain-retry']"));
        var link = Assert.Single(cut.FindAll($"a[href=\"/marketplace/stores/{Subdomain}\"]"));
        Assert.Contains("Ver Ecommerce", link.TextContent);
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

        cut.Find("header button.md\\:hidden").Click();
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
}
