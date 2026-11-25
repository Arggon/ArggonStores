using ArggonStores.Web.Layouts;
using System.Reflection;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.SignalR.Client;

namespace ArggonStores.Web.Tests.Components;

public class PosLayoutTest : BunitContext
{
    private readonly Guid _storeId = Guid.NewGuid();

    private Mock<IAuthState> _auth = null!;
    private bool _authIsAuthenticated = true;

    private KeyBinding? _drawerEscapeBinding;
    private int _drawerEscapePriority;
    private Func<bool>? _drawerEscapeCanExecute;
    private Func<KeyboardEventArgs, Task>? _drawerEscapeHandler;

    public PosLayoutTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private List<EcommerceOrderDto> _pendingOrders = new();

    private readonly List<(int Priority, Func<bool> CanExecute, Func<KeyboardEventArgs, Task> Handler)> _escapeBindings = new();

    private Task DispatchRegistryEscape()
    {
        var winner = _escapeBindings
            .Where(b => b.CanExecute())
            .OrderByDescending(b => b.Priority)
            .Select(b => b.Handler)
            .FirstOrDefault();
        return winner is null ? Task.CompletedTask : winner(new KeyboardEventArgs { Key = "Escape" });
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
                    if (binding.Key == "Escape")
                        _escapeBindings.Add((priority, canExecute, handler));
                    if (binding.Key != "Escape" || priority != 10) return;
                    _drawerEscapeBinding = binding;
                    _drawerEscapeHandler = handler;
                    _drawerEscapePriority = priority;
                    _drawerEscapeCanExecute = canExecute;
                })
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        return keyboard;
    }

    private void RegisterServices(bool allowPosSale = true, TaskCompletionSource? accessLoadGate = null)
    {
        _authIsAuthenticated = true;
        _auth = new Mock<IAuthState>();
        _auth.SetupGet(a => a.IsAuthenticated).Returns(() => _authIsAuthenticated);
        _auth.SetupGet(a => a.IsManager).Returns(true);
        _auth.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        _auth.SetupGet(a => a.User).Returns(() => _authIsAuthenticated
            ? new UserDto { Username = "cajero", FullName = "Cajero Test" }
            : null);
        _auth.Setup(a => a.InitializeAsync()).Returns(Task.CompletedTask);
        Services.AddSingleton(_auth.Object);

        var barcode = new Mock<IBarcodeScanService>();
        barcode.Setup(b => b.StartListeningAsync(It.IsAny<int>(), It.IsAny<int>())).Returns(Task.CompletedTask);
        barcode.Setup(b => b.StopListeningAsync()).Returns(Task.CompletedTask);
        Services.AddSingleton(barcode.Object);

        Services.AddSingleton(new Mock<IPosQuickAddService>().Object);
        Services.AddSingleton(new Mock<IOrderService>().Object);
        Services.AddSingleton(new Mock<ISaleService>().Object);

        var hub = new Mock<IOrdersHubClient>();
        hub.SetupGet(h => h.State).Returns(HubConnectionState.Disconnected);
        Services.AddSingleton(hub.Object);

        var poller = new Mock<IPendingOrdersPoller>();
        poller.Setup(p => p.RefreshAsync()).ReturnsAsync(true);
        poller.Setup(p => p.GetPending()).Returns(() => _pendingOrders);
        Services.AddSingleton(poller.Object);

        var dateTimeZone = new Mock<IDateTimeZoneService>();
        dateTimeZone
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TimeZoneInfo.Utc);
        Services.AddSingleton(dateTimeZone.Object);

        var checkout = new Mock<ICheckoutFacade>();
        checkout
            .Setup(f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(null, false, true, "no shift", false));
        Services.AddSingleton(checkout.Object);
        Services.AddSingleton(new Mock<IShiftActionService>().Object);

        Services.AddSingleton(KeyboardMock().Object);

        var access = new Mock<IStoreAccessState>();
        access.SetupGet(a => a.Loaded).Returns(true);
        access.SetupGet(a => a.SubscriptionsEnabled).Returns(!allowPosSale);
        access.SetupGet(a => a.Status).Returns(allowPosSale ? "Active" : "Suspended");
        access.SetupGet(a => a.CanCreatePosSale).Returns(allowPosSale);
        access.SetupGet(a => a.CanBrowseStorefront).Returns(allowPosSale);
        access.SetupGet(a => a.CanMutateCatalog).Returns(allowPosSale);
        access.SetupGet(a => a.CanUseBilling).Returns(true);
        access.SetupGet(a => a.CanExport).Returns(true);
        access.SetupGet(a => a.ShowAccessBanner).Returns(!allowPosSale);
        access.SetupGet(a => a.BannerText).Returns(
            allowPosSale ? "" : "Tu tienda está suspendida: no está visible para compradores.");
        access.SetupGet(a => a.BannerIcon).Returns(allowPosSale ? "info" : "block");
        access.SetupGet(a => a.BannerSeverity).Returns(allowPosSale ? "warning" : "error");
        access.SetupGet(a => a.BannerRole).Returns(allowPosSale ? "status" : "alert");
        access.SetupGet(a => a.BillingCtaHref).Returns("/inventory/subscription");
        access.SetupGet(a => a.BillingCtaLabel).Returns("Ir a Facturación");
        if (accessLoadGate is null)
        {
            access.Setup(a => a.EnsureLoadedAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        }
        else
        {
            access.Setup(a => a.EnsureLoadedAsync(It.IsAny<CancellationToken>())).Returns(accessLoadGate.Task);
        }

        access.Setup(a => a.RefreshAfterAccessDeniedAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        Services.AddSingleton(access.Object);
    }

    private static int LocationChangedHandlerCount(NavigationManager nav)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var field = typeof(NavigationManager).GetField("_locationChanged", flags)
            ?? throw new InvalidOperationException("NavigationManager._locationChanged backing field not found.");
        return (field.GetValue(nav) as Delegate)?.GetInvocationList().Length ?? 0;
    }

    [Fact]
    public async Task MobileSidebar_EscapeBinding_ClosesSidebar()
    {
        JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices();

        var cut = Render<PosLayout>();

        Assert.Equal("Escape", _drawerEscapeBinding!.Key);
        Assert.Equal(10, _drawerEscapePriority);
        Assert.False(_drawerEscapeCanExecute!());

        cut.Find(DrawerToggle).Click();
        Assert.True(_drawerEscapeCanExecute!());
        Assert.Contains("translate-x-0", cut.Find("aside").ClassName);

        await cut.InvokeAsync(() => _drawerEscapeHandler!(new KeyboardEventArgs { Key = "Escape" }));

        cut.WaitForAssertion(() =>
            Assert.Contains("-translate-x-full", cut.Find("aside").ClassName));
    }

    [Fact]
    public void Aside_Desktop_CarriesNoTranslate_FixedDescendantsNotTrapped()
    {
        RegisterServices();

        var cut = Render<PosLayout>();

        var className = cut.Find("#pos-mobile-nav").ClassName;
        Assert.Contains("md:translate-none", className);
        Assert.DoesNotContain("md:translate-x-0", className);
        Assert.Contains("-translate-x-full", className);
    }

    [Fact]
    public void SkipLink_IsFirstFocusableElement_TargetsFocusableMain()
    {
        RegisterServices();

        var cut = Render<PosLayout>();

        var skip = cut.Find("[data-testid='skip-to-main']");
        Assert.Equal("skip-to-main", cut.FindAll("a[href], button, input, select, textarea, [tabindex]")[0].GetAttribute("data-testid"));
        var href = skip.GetAttribute("href");
        Assert.NotNull(href);
        Assert.StartsWith("/", href);
        Assert.EndsWith("#main", href);
        Assert.NotEqual("#main", href);
        Assert.Equal("Saltar al contenido principal", skip.TextContent.Trim());
        Assert.Contains("skip-link", skip.ClassList);
        Assert.Contains("visually-hidden", skip.ClassList);
        Assert.NotNull(skip.Closest("#layout-pos"));

        var main = cut.Find("#main");
        Assert.Equal("main", main.TagName.ToLowerInvariant());
        Assert.Equal("-1", main.GetAttribute("tabindex"));
    }

    private const string DrawerToggle = "[data-testid='pos-drawer-toggle']";
    private const string DrawerBackdrop = "[data-testid='pos-drawer-backdrop']";

    [Fact]
    public void Drawer_Closed_ToggleCollapsed_NoDialogSemantics_NoBackdrop()
    {
        RegisterServices();

        var cut = Render<PosLayout>();

        var toggle = cut.Find(DrawerToggle);
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        Assert.Equal("pos-mobile-nav", toggle.GetAttribute("aria-controls"));
        Assert.Equal("Menú de navegación", toggle.GetAttribute("aria-label"));

        var aside = cut.Find("#pos-mobile-nav");
        Assert.Null(aside.GetAttribute("role"));
        Assert.Null(aside.GetAttribute("aria-modal"));
        Assert.Empty(cut.FindAll(DrawerBackdrop));
    }

    [Fact]
    public void Drawer_Open_ToggleExpanded_DialogSemantics_AndModalProtocolActivated()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices();

        var cut = Render<PosLayout>();
        cut.Find(DrawerToggle).Click();

        Assert.Equal("true", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));

        var aside = cut.Find("#pos-mobile-nav");
        Assert.Equal("dialog", aside.GetAttribute("role"));
        Assert.Equal("true", aside.GetAttribute("aria-modal"));
        Assert.Equal("-1", aside.GetAttribute("tabindex"));
        Assert.Equal("Menú de navegación", aside.GetAttribute("aria-label"));

        var backdrop = cut.Find(DrawerBackdrop);
        Assert.Equal("true", backdrop.GetAttribute("aria-hidden"));

        module.VerifyInvoke("activateDialog", 1);
        JSInterop.VerifyNotInvoke("deactivateDialog");
    }

    [Fact]
    public void Drawer_ToggleClosed_DialogSemanticsDropped_AndProtocolReleased()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices();

        var cut = Render<PosLayout>();
        cut.Find(DrawerToggle).Click();
        cut.Find(DrawerToggle).Click();

        Assert.Equal("false", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
        var aside = cut.Find("#pos-mobile-nav");
        Assert.Null(aside.GetAttribute("role"));
        Assert.Null(aside.GetAttribute("aria-modal"));
        Assert.Empty(cut.FindAll(DrawerBackdrop));

        module.VerifyInvoke("activateDialog", 1);
        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public void Drawer_BackdropClick_Closes_AndReleasesProtocol()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices();

        var cut = Render<PosLayout>();
        cut.Find(DrawerToggle).Click();
        cut.Find(DrawerBackdrop).Click();

        Assert.Equal("false", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
        Assert.Null(cut.Find("#pos-mobile-nav").GetAttribute("role"));
        Assert.Empty(cut.FindAll(DrawerBackdrop));
        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public async Task Drawer_EscapeClose_ReleasesProtocol()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices();

        var cut = Render<PosLayout>();
        cut.Find(DrawerToggle).Click();
        Assert.True(_drawerEscapeCanExecute!());

        await cut.InvokeAsync(() => _drawerEscapeHandler!(new KeyboardEventArgs { Key = "Escape" }));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("false", cut.Find(DrawerToggle).GetAttribute("aria-expanded"));
            Assert.Null(cut.Find("#pos-mobile-nav").GetAttribute("role"));
        });
        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public async Task Drawer_Open_Dispose_ReleasesProtocol()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices();

        var cut = Render<PosLayout>();
        cut.Find(DrawerToggle).Click();
        module.VerifyInvoke("activateDialog", 1);

        await cut.Instance.DisposeAsync();

        module.VerifyInvoke("deactivateDialog", 1);
    }

    [Fact]
    public async Task RemoteLogout_ClearsAuthedShell_AndNavigatesReceivingTabToLoginOnce()
    {
        RegisterServices();
        var cut = Render<PosLayout>();
        Assert.NotEmpty(cut.FindAll("#pos-pending-orders-sidebar"));

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        Assert.Empty(nav.History);

        _authIsAuthenticated = false;
        await cut.InvokeAsync(() => _auth.Raise(a => a.OnChange += null));

        var navigation = Assert.Single(nav.History);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Login, navigation.Uri);
        Assert.Empty(cut.FindAll("#pos-pending-orders-sidebar"));
    }

    [Fact]
    public async Task LocalLogout_FiresOnChangeAndDefensiveRedirect_NavigatesToLoginExactlyOnce()
    {
        RegisterServices();
        var cut = Render<PosLayout>();
        _auth.Setup(a => a.Logout()).Returns(Task.CompletedTask);

        _authIsAuthenticated = false;
        await cut.InvokeAsync(() => cut.Find("button[aria-label='Cerrar sesión']").Click());

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        var navigation = Assert.Single(nav.History);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Login, navigation.Uri);
        _auth.Verify(a => a.Logout(), Times.Once);
    }

    [Fact]
    public async Task AuthStateChanged_WhileAuthenticated_DoesNotNavigate()
    {
        RegisterServices();
        var cut = Render<PosLayout>();

        await cut.InvokeAsync(() => _auth.Raise(a => a.OnChange += null));

        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
        Assert.NotEmpty(cut.FindAll("#pos-pending-orders-sidebar"));
    }

    [Fact]
    public void OrderDetail_OpenedFromMobileDrawer_RendersOutsideTheDrawer()
    {
        JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices();
        _pendingOrders = new List<EcommerceOrderDto>
        {
            new()
            {
                CustomerName = "Cliente Drawer",
                CustomerEmail = "un.correo.bastante.largo@ejemplo.com.ar",
                PaymentStatus = "Pending",
                Total = 1500m,
                CreatedAt = DateTimeOffset.UtcNow,
            },
        };

        var cut = Render<PosLayout>();
        cut.Find(DrawerToggle).Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pos-pending-orders-sidebar button.w-full")));
        cut.Find("#pos-pending-orders-sidebar button.w-full").Click();

        var heading = cut.WaitForElement("h3");
        Assert.Equal("Detalle del pedido", heading.TextContent);
        var dialog = cut.Find("[role='dialog'][aria-labelledby]");
        Assert.Null(dialog.Closest("#pos-mobile-nav"));
        Assert.NotNull(dialog.Closest("#layout-pos"));
        var backdrop = dialog.Closest(".fixed.inset-0")!;
        Assert.Equal("layout-pos", backdrop.ParentElement!.Id);
        Assert.Contains("translate-x-0", cut.Find("#pos-mobile-nav").ClassName);
        Assert.Contains("un.correo.bastante.largo@ejemplo.com.ar", dialog.TextContent);
    }

    [Fact]
    public void OrderDetail_Closed_LeavesNothingInTheOverlayOutlet()
    {
        JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices();
        _pendingOrders = new List<EcommerceOrderDto>
        {
            new() { CustomerName = "Cliente Cierre", PaymentStatus = "Pending", Total = 10m, CreatedAt = DateTimeOffset.UtcNow },
        };

        var cut = Render<PosLayout>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pos-pending-orders-sidebar button.w-full")));
        cut.Find("#pos-pending-orders-sidebar button.w-full").Click();
        cut.WaitForElement("h3");

        cut.Find("[role='dialog'] button[aria-label='Cerrar']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog'][aria-labelledby]")));
        Assert.Empty(cut.FindAll("#layout-pos > .fixed.inset-0"));
    }

    [Fact]
    public void OrderDetail_Escape_UnderPosLayout_Closes_ThenReopensAndClosesAgain()
    {
        JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices();
        _pendingOrders = new List<EcommerceOrderDto>
        {
            new() { CustomerName = "Cliente Esc", PaymentStatus = "Pending", Total = 10m, CreatedAt = DateTimeOffset.UtcNow },
        };

        var cut = Render<PosLayout>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pos-pending-orders-sidebar button.w-full")));
        cut.Find("#pos-pending-orders-sidebar button.w-full").Click();
        cut.WaitForElement("[role='dialog'][aria-labelledby]");

        cut.Find("[role='dialog'][aria-labelledby]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog'][aria-labelledby]")));

        cut.Find("#pos-pending-orders-sidebar button.w-full").Click();
        cut.WaitForElement("[role='dialog'][aria-labelledby]");
        cut.Find("[role='dialog'] button[aria-label='Cerrar']").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog'][aria-labelledby]")));
    }

    [Fact]
    public async Task OrderDetail_EscapeInOpenDrawer_KeepsDrawerOpen_ThenNextEscapeClosesDrawer()
    {
        JSInterop.SetupModule("./js/modalDialog.js");
        RegisterServices();
        _pendingOrders = new List<EcommerceOrderDto>
        {
            new() { CustomerName = "Cliente Esc", PaymentStatus = "Pending", Total = 10m, CreatedAt = DateTimeOffset.UtcNow },
        };

        var cut = Render<PosLayout>();
        cut.Find(DrawerToggle).Click();
        Assert.Contains("translate-x-0", cut.Find("aside").ClassName);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pos-pending-orders-sidebar button.w-full")));
        cut.Find("#pos-pending-orders-sidebar button.w-full").Click();
        cut.WaitForElement("[role='dialog'][aria-labelledby]");

        cut.Find("[role='dialog'][aria-labelledby]").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        await cut.InvokeAsync(DispatchRegistryEscape);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog'][aria-labelledby]")));
        Assert.Contains("translate-x-0", cut.Find("aside").ClassName);
        Assert.DoesNotContain("-translate-x-full", cut.Find("aside").ClassName);

        await cut.InvokeAsync(DispatchRegistryEscape);
        cut.WaitForAssertion(() =>
            Assert.Contains("-translate-x-full", cut.Find("aside").ClassName));
    }

    [Fact]
    public void T_ui_s2a_pos_denied_RedirectsToBillingHome()
    {
        RegisterServices(allowPosSale: false);
        var nav = Services.GetRequiredService<BunitNavigationManager>();
        nav.NavigateTo(AppRoutes.Home);

        var cut = Render<PosLayout>();

        cut.WaitForAssertion(() =>
        {
            var redirect = Assert.Single(nav.History, h => h.Uri == "inventory/subscription");
            Assert.True(redirect.Options.ReplaceHistoryEntry);
        });
        Assert.NotEmpty(cut.FindAll("[data-testid='pos-access-redirecting']"));
        Assert.Empty(cut.FindAll("[data-testid='pos-access-restricted']"));
    }

    [Fact]
    public void T_ui_s2a_pos_allowed_DoesNotRedirect()
    {
        RegisterServices(allowPosSale: true);
        var nav = Services.GetRequiredService<BunitNavigationManager>();
        nav.NavigateTo(AppRoutes.Home);

        Render<PosLayout>();

        Assert.DoesNotContain(nav.History, h => h.Uri == "inventory/subscription");
    }

    [Fact]
    public void T_ui_s2a_non_pos_host_denied_DoesNotRedirect()
    {
        RegisterServices(allowPosSale: false);

        var cut = Render<PosLayout>(p => p.Add(c => c.Body, (RenderFragment)(b =>
        {
            b.OpenElement(0, "p");
            b.AddAttribute(1, "data-testid", "non-pos-host-body");
            b.AddContent(2, "host body");
            b.CloseElement();
        })));

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        Assert.DoesNotContain(nav.History, h => h.Uri == "inventory/subscription");
        Assert.Empty(cut.FindAll("[data-testid='pos-access-redirecting']"));
        Assert.Contains("host body", cut.Find("[data-testid='non-pos-host-body']").TextContent);
    }

    [Fact]
    public async Task T_ui_s2a_dispose_during_access_load_DoesNotLeaveLocationChangedHandler()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        RegisterServices(allowPosSale: false, accessLoadGate: gate);
        var nav = Services.GetRequiredService<BunitNavigationManager>();
        nav.NavigateTo(AppRoutes.Home);

        var cut = Render<PosLayout>();
        Assert.Equal(0, LocationChangedHandlerCount(nav));

        await cut.Instance.DisposeAsync();
        gate.SetResult();
        await Task.Yield();
        await cut.InvokeAsync(() => { });

        Assert.Equal(0, LocationChangedHandlerCount(nav));
        nav.NavigateTo(AppRoutes.Home);
        Assert.DoesNotContain(nav.History, h => h.Uri == "inventory/subscription");
    }

    [Fact]
    public void T_ui_s2a_layout_reuse_root_to_pos_denied_Redirects()
    {
        RegisterServices(allowPosSale: false);
        var nav = Services.GetRequiredService<BunitNavigationManager>();
        var cut = Render<PosLayout>();
        Assert.DoesNotContain(nav.History, h => h.Uri == "inventory/subscription");
        Assert.True(LocationChangedHandlerCount(nav) >= 1);

        nav.NavigateTo(AppRoutes.Home);

        cut.WaitForAssertion(() =>
        {
            var redirect = Assert.Single(nav.History, h => h.Uri == "inventory/subscription");
            Assert.True(redirect.Options.ReplaceHistoryEntry);
        });
        Assert.NotEmpty(cut.FindAll("[data-testid='pos-access-redirecting']"));
    }
}
