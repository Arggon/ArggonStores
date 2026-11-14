using ArggonStores.Shared.Account;
using ArggonStores.Shared.Payment;
using ArggonStores.Web.Pages.Account;
using ArggonStores.Web.Services;
using ArggonStores.Web.Tests.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Accounts-host pages (openspec add-customer-checkout-profile, group 3): auth gate with
/// inline sign-in, profile editing, password change, address management and the
/// cross-store order history.
/// </summary>
public class AccountPagesTest : BunitContext
{
    private static readonly Guid AddressId = Guid.NewGuid();
    private static readonly Guid AddressId2 = Guid.NewGuid();

    private readonly Mock<ICustomerSessionState> _customerSession = new();
    private readonly Mock<ICustomerAccountClient> _accountClient = new();
    private readonly Mock<IAddressService> _addressService = new();

    public AccountPagesTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _customerSession.Setup(s => s.InitializeAsync()).Returns(Task.CompletedTask);
        _customerSession.Setup(s => s.GetAntiforgeryTokenAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync("csrf-token");

        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto>().AsReadOnly());

        Services.AddSingleton(_customerSession.Object);
        Services.AddSingleton(_accountClient.Object);
        Services.AddSingleton(_addressService.Object);
        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags());
    }

    private void SetupAuthenticated()
    {
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(true);
        _customerSession.SetupGet(s => s.Customer).Returns(new CustomerDto
        {
            Id = Guid.NewGuid(),
            Email = "jane@test.com",
            FullName = "Jane Doe",
            Phone = "+51 999 888 777"
        });
        _customerSession.SetupGet(s => s.AccessToken).Returns("customer-access-token");
    }

    private void SetupGuest() => _customerSession.SetupGet(s => s.IsAuthenticated).Returns(false);

    private static CustomerAddressDto SampleAddress(Guid id, string label = "Casa", bool isDefault = false) => new()
    {
        Id = id,
        Label = label,
        Line1 = "Av Siempre Viva 123",
        City = "Lima",
        StateOrProvince = "Lima",
        PostalCode = "15001",
        IsDefault = isDefault
    };

    private static CustomerOrderDto SampleOrder(Guid id, string storeName, string subdomain, string status = "PendingPayment") => new()
    {
        Id = id,
        StoreName = storeName,
        StoreSubdomain = subdomain,
        Status = status,
        PaymentStatus = "Pending",
        Total = 25.5m,
        CreatedAt = DateTimeOffset.Parse("2026-09-01T12:00:00Z")
    };

    [Fact]
    public void Profile_ShowsDataRightsControls_WhenAuthenticated()
    {
        // #742: right of access (JSON export) and right of suppression (account delete)
        // must be reachable from the profile page.
        SetupAuthenticated();
        var cut = Render<MyProfile>();

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find("[data-testid='account-data-rights']"));
            Assert.NotNull(cut.Find("[data-testid='export-data']"));
            Assert.NotNull(cut.Find("[data-testid='account-delete']"));
            Assert.NotNull(cut.Find("[data-testid='delete-password']"));
            Assert.NotNull(cut.Find("[data-testid='delete-confirmation']"));
            Assert.NotNull(cut.Find("[data-testid='delete-account']"));
        });
    }

    // ── 3.4 auth gate ──

    [Fact]
    public void Profile_Guest_ShowsInlineSignInPanel_InsteadOfContent()
    {
        SetupGuest();
        var cut = Render<MyProfile>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-auth-gate']")));
        Assert.Empty(cut.FindAll("[data-testid='account-profile-page']"));
    }

    [Fact]
    public async Task Profile_Guest_InlineSignIn_CallsLoginAndRevealsContent()
    {
        SetupGuest();
        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-auth-gate']")));

        var auth = new CustomerAuthResponse
        {
            AccessToken = "new-access-token",
            Customer = new CustomerDto { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane Doe" }
        };
        _accountClient
            .Setup(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(auth)
            .Callback(() => SetupAuthenticated()); // session adopts the sign-in

        cut.Find("[data-testid='account-login-email']").Input("jane@test.com");
        cut.Find("[data-testid='account-login-password']").Input("Passw0rd1!");
        cut.Find("[data-testid='account-login-submit']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-profile-page']")));
        _accountClient.Verify(c => c.LoginAsync(
            It.Is<CustomerLoginRequest>(r => r.Email == "jane@test.com" && r.Password == "Passw0rd1!"),
            It.IsAny<CancellationToken>()), Times.Once);
        _customerSession.Verify(s => s.ApplySignIn("new-access-token", auth.Customer), Times.Once);
        await Task.CompletedTask;
    }

    [Fact]
    public void Profile_Guest_FailedSignIn_ShowsError_AndStaysOnGate()
    {
        SetupGuest();
        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-auth-gate']")));

        _accountClient
            .Setup(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerApiException("Email o contraseña incorrectos."));

        cut.Find("[data-testid='account-login-email']").Input("jane@test.com");
        cut.Find("[data-testid='account-login-password']").Input("wrong");
        cut.Find("[data-testid='account-login-submit']").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "Email o contraseña incorrectos.",
            cut.Find("[data-testid='account-login-error']").TextContent.Trim()));
        Assert.Empty(cut.FindAll("[data-testid='account-profile-page']"));
    }

    [Fact]
    public void Profile_RestoreFailed_ShowsExplicitNoticeWithRetry_InsteadOfSilentGuestGate()
    {
        // bug-storefront-session-budgets-lockout manifestation 3: a hard load whose
        // bootstrap could not run (budget exhausted) must say so and offer the retry.
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(false);
        _customerSession.SetupGet(s => s.RestoreStatus).Returns(CustomerSessionRestoreStatus.Failed);
        _customerSession.SetupGet(s => s.RestoreError).Returns("Demasiados intentos. Intentá nuevamente en 60 segundos");
        _customerSession
            .Setup(s => s.RetryRestoreAsync())
            .Callback(SetupAuthenticated)
            .Returns(Task.CompletedTask);

        var cut = Render<MyProfile>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-restore-failed']")));
        Assert.Contains("Demasiados intentos. Intentá nuevamente en 60 segundos", cut.Markup);
        // The sign-in panel stays available as the alternative path.
        Assert.NotNull(cut.Find("[data-testid='account-auth-gate']"));

        cut.Find("[data-testid='account-restore-retry']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-profile-page']")));
        _customerSession.Verify(s => s.RetryRestoreAsync(), Times.Once);
    }

    [Fact]
    public void Profile_GuestWithoutFailure_ShowsNoRestoreNotice()
    {
        SetupGuest();
        var cut = Render<MyProfile>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-auth-gate']")));
        Assert.Empty(cut.FindAll("[data-testid='account-restore-failed']"));
    }

    [Fact]
    public void Orders_Guest_ShowsInlineSignInPanel()
    {
        SetupGuest();
        var cut = Render<MyOrders>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-auth-gate']")));
        Assert.Empty(cut.FindAll("[data-testid='account-orders-page']"));
        _accountClient.Verify(c => c.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Orders_DirectPageLoad_SessionRestoresAfterRender_LoadsOrdersOnce()
    {
        // bug-issue-59: on a full page load the session restoration (refresh → /me) can
        // complete AFTER the page initialized while IsAuthenticated was still false.
        // The page must react to the session change and load exactly once.
        var isAuthenticated = false;
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(() => isAuthenticated);

        var order = SampleOrder(Guid.NewGuid(), "Mi Tienda", "mi-tienda");
        _accountClient
            .Setup(c => c.GetOrdersAsync(1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<CustomerOrderDto>
            {
                Items = new List<CustomerOrderDto> { order }.AsReadOnly(),
                Page = 1,
                PageSize = 10,
                TotalCount = 1
            });

        var cut = Render<MyOrders>();

        // Session still restoring: no orders request, no stuck-forever state afterwards.
        _accountClient.Verify(
            c => c.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()),
            Times.Never);

        // The refresh exchange completes and the session container notifies subscribers.
        isAuthenticated = true;
        _customerSession.Raise(s => s.OnChange += null);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='order-row-{order.Id}']")));
        _accountClient.Verify(
            c => c.GetOrdersAsync(1, 10, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Orders_HardLoad_SessionRestoresLate_RendersWithoutTestDrivenRerender()
    {
        // bug-myorders-hard-load-still-stuck-after-session-restore: composed page
        // (CustomerAuthGate lives inside MyOrders) on a hard load. The session flip
        // arrives via OnChange AFTER init; the load runs through InvokeAsync, which
        // does NOT trigger a render. The page must re-render itself once the fetch
        // completes — no WaitFor*/Render() polling allowed here (that would mask the
        // bug the way the #110 standalone test did).
        var isAuthenticated = false;
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(() => isAuthenticated);

        var order = SampleOrder(Guid.NewGuid(), "Mi Tienda", "mi-tienda");
        var fetchTcs = new TaskCompletionSource<PaginatedResponse<CustomerOrderDto>>();
        _accountClient
            .Setup(c => c.GetOrdersAsync(1, 10, It.IsAny<CancellationToken>()))
            .Returns(fetchTcs.Task);

        var cut = Render<MyOrders>();

        // Still restoring: the gate shows its bootstrap loader and no fetch ran.
        Assert.Empty(cut.FindAll("[data-testid='account-orders-page']"));

        isAuthenticated = true;
        _customerSession.Raise(s => s.OnChange += null);

        // Let the dispatcher process the subscribers exactly like the browser does:
        // the load starts and SUSPENDS on the in-flight request, then the gate's
        // re-render paints "Cargando pedidos...". (A synchronously-completing mock
        // would hide this interleaving — the real network never completes in-line.)
        // bug-webtests-full-suite-flakes-under-load: this was a fixed 50ms pump and
        // the gate's re-render kept losing that race under full-suite load. Polling
        // the rendered MARKUP does not drive any render (only Render()/WaitFor*
        // would mask the #110 bug this test owns), so the assertion keeps proving
        // the page re-rendered ITSELF — just with a deadline instead of a guess.
        await Common.WaitUntil.WaitUntilAsync(
            () => cut.Markup.Contains("Cargando pedidos"),
            description: "gate re-rendered into its loading state after the session restored");

        fetchTcs.SetResult(new PaginatedResponse<CustomerOrderDto>
        {
            Items = new List<CustomerOrderDto> { order }.AsReadOnly(),
            Page = 1,
            PageSize = 10,
            TotalCount = 1
        });
        await fetchTcs.Task;

        // Pump the dispatcher (Task.Delay never re-renders the CUT) until the component
        // renders the row on its own — no test-driven Render() masking the behavior.
        // Poll the rendered MARKUP, not the DOM tree, exactly like the MyProfile
        // hard-load sibling: bUnit's DOM does not reliably resync for renders that
        // complete from a TaskCompletionSource continuation, while the markup view
        // is always current (this FindAll-based wait was the 5s flake the load repro
        // captured — bug-webtests-full-suite-flakes-under-load).
        await Common.WaitUntil.WaitUntilAsync(
            () => cut.Markup.Contains($"order-row-{order.Id}"),
            description: "order row rendered after the fetch completed without a test-driven re-render");

        // The fetch succeeded — the DOM must have left the loading state on its own.
        Assert.DoesNotContain("orders-loading", cut.Markup);
    }

    [Fact]
    public void Orders_FetchFails_ShowsErrorState_NotStuckLoading()
    {
        SetupAuthenticated();
        _accountClient
            .Setup(c => c.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerApiException("orders unavailable"));

        var cut = Render<MyOrders>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='orders-error']")));
        Assert.Empty(cut.FindAll("[data-testid='orders-loading']"));
        Assert.Empty(cut.FindAll("[data-testid^='order-row-']"));
    }

    [Fact]
    public void Orders_SessionChange_AfterFirstLoad_DoesNotReload()
    {
        // SPA navigation case: session already restored at init → single load, even when
        // later session notifications arrive (e.g. profile updates).
        SetupAuthenticated();
        var order = SampleOrder(Guid.NewGuid(), "Mi Tienda", "mi-tienda");
        _accountClient
            .Setup(c => c.GetOrdersAsync(1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<CustomerOrderDto>
            {
                Items = new List<CustomerOrderDto> { order }.AsReadOnly(),
                Page = 1,
                PageSize = 10,
                TotalCount = 1
            });

        var cut = Render<MyOrders>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='order-row-{order.Id}']")));

        _customerSession.Raise(s => s.OnChange += null);
        cut.Render();

        _accountClient.Verify(
            c => c.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // ── profile session restoration (task-apply-reactive-session-restoration-pattern-to-myprofile,
    //    same reactive family as the MyOrders tests above) ──

    [Fact]
    public void Profile_DirectPageLoad_SessionRestoresAfterRender_LoadsProfileDataOnce()
    {
        // bug-issue-59 on MyProfile: on a full page load the session restoration can
        // complete AFTER the page initialized while IsAuthenticated was still false.
        // The page must react to the session change and load the prefill + addresses
        // exactly once.
        var isAuthenticated = false;
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(() => isAuthenticated);
        _customerSession.SetupGet(s => s.Customer).Returns(new CustomerDto
        {
            Id = Guid.NewGuid(),
            Email = "jane@test.com",
            FullName = "Jane Doe",
            Phone = "+51 999 888 777"
        });

        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto> { SampleAddress(AddressId) }.AsReadOnly());

        var cut = Render<MyProfile>();

        // Session still restoring: no addresses request ran.
        _addressService.Verify(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()), Times.Never);

        // The refresh exchange completes and the session container notifies subscribers.
        isAuthenticated = true;
        _customerSession.Raise(s => s.OnChange += null);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-row-{AddressId}']")));
        Assert.Equal("Jane Doe", cut.Find("[data-testid='profile-name']").GetAttribute("value"));
        _addressService.Verify(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Profile_HardLoad_SessionRestoresLate_RendersWithoutTestDrivenRerender()
    {
        // Composed page (CustomerAuthGate lives inside MyProfile) on a hard load: the
        // session flip arrives via OnChange AFTER init; the load runs through
        // InvokeAsync, which does NOT trigger a render. The page must re-render itself
        // once the fetch completes — no WaitFor*/Render() polling allowed here (that
        // would mask the bug the way the #110 standalone test did).
        var isAuthenticated = false;
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(() => isAuthenticated);
        _customerSession.SetupGet(s => s.Customer).Returns(new CustomerDto
        {
            Id = Guid.NewGuid(),
            Email = "jane@test.com",
            FullName = "Jane Doe",
            Phone = "+51 999 888 777"
        });

        var addressesTcs = new TaskCompletionSource<IReadOnlyList<CustomerAddressDto>>();
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .Returns(addressesTcs.Task);

        var cut = Render<MyProfile>();

        // Still restoring: the gate has not revealed the protected content, no fetch ran.
        Assert.Empty(cut.FindAll("[data-testid='account-profile-page']"));
        _addressService.Verify(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()), Times.Never);

        isAuthenticated = true;
        _customerSession.Raise(s => s.OnChange += null);

        // Let the dispatcher process the subscribers exactly like the browser does:
        // the load starts and SUSPENDS on the in-flight request, then the gate's
        // re-render paints "Cargando direcciones...". (A synchronously-completing mock
        // would hide this interleaving — the real network never completes in-line.)
        // Same load tolerance as the MyOrders hard-load test above: deadline-based
        // markup polling, no render-driving waits (bug-webtests-full-suite-flakes-under-load).
        await Common.WaitUntil.WaitUntilAsync(
            () => cut.Markup.Contains("Cargando direcciones"),
            description: "gate re-rendered into its loading state after the session restored");

        addressesTcs.SetResult(new List<CustomerAddressDto> { SampleAddress(AddressId) }.AsReadOnly());
        await addressesTcs.Task;

        // Pump the dispatcher (Task.Delay never re-renders the CUT) until the component
        // leaves the loading state on its own — no test-driven Render() here (that
        // would mask a missing StateHasChanged). Poll the rendered MARKUP, not the DOM
        // tree: bUnit's DOM does not reliably resync for renders that complete from a
        // TaskCompletionSource continuation, while the markup view is always current.
        await Common.WaitUntil.WaitUntilAsync(
            () => cut.Markup.Contains($"address-row-{AddressId}") && !cut.Markup.Contains("Cargando direcciones"),
            description: "address row rendered after the fetch completed without a test-driven re-render");

        // The fetch succeeded — the DOM must have left the loading state on its own.
        Assert.DoesNotContain("Cargando direcciones", cut.Markup);
        Assert.Contains("Jane Doe", cut.Markup);
    }

    [Fact]
    public async Task Profile_HardLoad_GateDrivenRestoration_OnNetworkContinuation_LoadsOnceWithoutTestDrivenRender()
    {
        // bug-myprofile-hard-load-never-loads-profile-data: real-browser interleaving
        // captured with an instrumented trace. On a hard load the restoration is driven
        // by the gate's InitializeAsync (the page already subscribed in OnInitialized);
        // it completes on a network continuation OUTSIDE the renderer's synchronization
        // context (SynchronizationContext.Current == null in the browser), and OnChange
        // fires from there. The page must load through its OnChange handler and re-render
        // itself — no test-driven Render(), no manual Raise from the test thread.
        var isAuthenticated = false;
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(() => isAuthenticated);
        _customerSession.SetupGet(s => s.Customer).Returns(new CustomerDto
        {
            Id = Guid.NewGuid(),
            Email = "jane@test.com",
            FullName = "Jane Doe",
            Phone = "+51 999 888 777"
        });

        var restoreTcs = new TaskCompletionSource();
        _customerSession.Setup(s => s.InitializeAsync()).Returns(restoreTcs.Task);

        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto> { SampleAddress(AddressId) }.AsReadOnly());

        var cut = Render<MyProfile>();

        // The gate is bootstrapping: protected content hidden, no data fetch yet.
        Assert.Empty(cut.FindAll("[data-testid='account-profile-page']"));
        _addressService.Verify(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()), Times.Never);

        // The restoration completes on a thread-pool continuation, exactly like the
        // browser's fetch callback: off the renderer context, OnChange fires from there.
        isAuthenticated = true;
        await Task.Run(() =>
        {
            _customerSession.Raise(s => s.OnChange += null);
            restoreTcs.SetResult();
        });

        // The page must leave the loading state on its own (poll the MARKUP: bUnit's DOM
        // does not reliably resync for renders completing from TCS continuations).
        await Common.WaitUntil.WaitUntilAsync(
            () => cut.Markup.Contains($"address-row-{AddressId}") && !cut.Markup.Contains("Cargando direcciones"),
            description: "address row rendered after gate-driven restoration without a test-driven re-render");

        Assert.Contains("Jane Doe", cut.Markup);
        _addressService.Verify(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Profile_RestorationCompletingDuringGateBootstrap_StillLoadsExactlyOnce()
    {
        // Ordering contract pinned by the same bug: MyProfile must subscribe to
        // CustomerSession.OnChange synchronously in OnInitialized — BEFORE the child
        // gate's InitializeAsync can complete — so even a restoration that finishes
        // during gate bootstrap notifies the page and produces exactly one load.
        // A page that subscribes late (after an await) or never misses this
        // notification and would stay on "Cargando direcciones..." forever.
        var isAuthenticated = false;
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(() => isAuthenticated);
        _customerSession.SetupGet(s => s.Customer).Returns(new CustomerDto
        {
            Id = Guid.NewGuid(),
            Email = "jane@test.com",
            FullName = "Jane Doe",
            Phone = "+51 999 888 777"
        });
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto> { SampleAddress(AddressId) }.AsReadOnly());

        _customerSession
            .Setup(s => s.InitializeAsync())
            .Returns(Task.CompletedTask)
            .Callback(() =>
            {
                // Restoration "completes" while the gate is still initializing.
                isAuthenticated = true;
                _customerSession.Raise(s => s.OnChange += null);
            });

        var cut = Render<MyProfile>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-row-{AddressId}']")));
        Assert.Contains("Jane Doe", cut.Markup);
        _addressService.Verify(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Profile_InlineSignIn_AfterPageInitialized_LoadsProfileDataExactlyOnce()
    {
        // task-add-inline-sign-in-test-for-myprofile-reactive-load: the inline
        // sign-in path fixed by the same reactive pattern. The page initializes as a
        // guest (OnInitializedAsync returns early); the gate then establishes the
        // session through ApplySignIn, which notifies subscribers — the page's
        // OnChange handler must run the prefill + addresses load exactly once.
        // Without the OnChange subscription the gate reveals the content but the
        // data never loads (prefill empty, "Cargando direcciones..." forever).
        SetupGuest();

        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto> { SampleAddress(AddressId) }.AsReadOnly());

        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-auth-gate']")));

        // Guests never hit the API: no load ran while the gate was showing.
        _addressService.Verify(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()), Times.Never);

        var auth = new CustomerAuthResponse
        {
            AccessToken = "new-access-token",
            Customer = new CustomerDto
            {
                Id = Guid.NewGuid(),
                Email = "jane@test.com",
                FullName = "Jane Doe",
                Phone = "+51 999 888 777"
            }
        };
        _accountClient
            .Setup(c => c.LoginAsync(It.IsAny<CustomerLoginRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(auth)
            .Callback(() =>
            {
                // The real CustomerSessionState.ApplySignIn flips the session and
                // raises OnChange (NotifyStateChanged); the mock replicates both.
                SetupAuthenticated();
                _customerSession.Raise(s => s.OnChange += null);
            });

        cut.Find("[data-testid='account-login-email']").Input("jane@test.com");
        cut.Find("[data-testid='account-login-password']").Input("Passw0rd1!");
        cut.Find("[data-testid='account-login-submit']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-profile-page']")));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-row-{AddressId}']")));
        Assert.Equal("Jane Doe", cut.Find("[data-testid='profile-name']").GetAttribute("value"));
        Assert.Equal("+51 999 888 777", cut.Find("[data-testid='profile-phone']").GetAttribute("value"));
        Assert.DoesNotContain("Cargando direcciones", cut.Markup);

        // Single load: later session notifications (e.g. the gate re-render after
        // ApplySignIn) must not re-fetch — the hasLoadedProfileData guard holds.
        _customerSession.Raise(s => s.OnChange += null);
        cut.Render();
        _addressService.Verify(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Profile_AddressFetchFails_ShowsErrorState_NotStuckLoading()
    {
        SetupAuthenticated();
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerApiException("addresses unavailable"));

        var cut = Render<MyProfile>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='address-error']")));
        Assert.DoesNotContain("Cargando direcciones", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid^='address-row-']"));
    }

    [Fact]
    public void Profile_SessionChange_AfterFirstLoad_DoesNotReload()
    {
        // SPA navigation case: session already restored at init → single load, even
        // when later session notifications arrive (e.g. profile updates).
        SetupAuthenticated();
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto> { SampleAddress(AddressId) }.AsReadOnly());

        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-row-{AddressId}']")));

        _customerSession.Raise(s => s.OnChange += null);
        cut.Render();

        _addressService.Verify(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── 3.1 profile ──

    [Fact]
    public void Profile_Authenticated_PrefillsFromSession()
    {
        SetupAuthenticated();
        var cut = Render<MyProfile>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-profile-page']")));
        Assert.Equal("Jane Doe", cut.Find("[data-testid='profile-name']").GetAttribute("value"));
        Assert.Equal("+51 999 888 777", cut.Find("[data-testid='profile-phone']").GetAttribute("value"));
    }

    [Fact]
    public async Task Profile_Save_CallsUpdateProfile_AndReflectsInSession()
    {
        SetupAuthenticated();
        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-profile-page']")));

        var updated = new CustomerDto { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane Updated", Phone = "+51 111" };
        CustomerProfileUpdateRequest? captured = null;
        _accountClient
            .Setup(c => c.UpdateProfileAsync(It.IsAny<CustomerProfileUpdateRequest>(), It.IsAny<CancellationToken>()))
            .Callback((CustomerProfileUpdateRequest r, CancellationToken _) => captured = r)
            .ReturnsAsync(updated);

        cut.Find("[data-testid='profile-name']").Input("Jane Updated");
        cut.Find("[data-testid='profile-phone']").Input("+51 111");
        cut.Find("[data-testid='profile-save']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='profile-saved']")));
        Assert.Equal("Jane Updated", captured!.FullName);
        Assert.Equal("+51 111", captured.Phone);
        _customerSession.Verify(s => s.UpdateCustomer(updated), Times.Once);
        await Task.CompletedTask;
    }

    [Fact]
    public void Profile_ChangePassword_CallsService_AndConfirms()
    {
        SetupAuthenticated();
        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-profile-page']")));

        CustomerChangePasswordRequest? captured = null;
        _accountClient
            .Setup(c => c.ChangePasswordAsync(It.IsAny<CustomerChangePasswordRequest>(), It.IsAny<CancellationToken>()))
            .Callback((CustomerChangePasswordRequest r, CancellationToken _) => captured = r)
            .Returns(Task.CompletedTask);

        cut.Find("[data-testid='password-current']").Input("OldPassw0rd1");
        cut.Find("[data-testid='password-new']").Input("NewPassw0rd2");
        cut.Find("[data-testid='password-save']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='password-saved']")));
        Assert.Equal("OldPassw0rd1", captured!.CurrentPassword);
        Assert.Equal("NewPassw0rd2", captured.NewPassword);
    }

    [Fact]
    public void Profile_ChangePassword_WrongCurrent_ShowsServerError()
    {
        SetupAuthenticated();
        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-profile-page']")));

        _accountClient
            .Setup(c => c.ChangePasswordAsync(It.IsAny<CustomerChangePasswordRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerApiException("The current password is incorrect."));

        cut.Find("[data-testid='password-current']").Input("wrong");
        cut.Find("[data-testid='password-new']").Input("NewPassw0rd2");
        cut.Find("[data-testid='password-save']").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "The current password is incorrect.",
            cut.Find("[data-testid='password-error']").TextContent.Trim()));
    }

    // ── 3.2 addresses ──

    // Regression coverage for task-issue-63 (same defect class as #277 / PR #336):
    // every address-form input must be wrapped in a visible <label> (label-wrapper
    // pattern from StorefrontCheckout) instead of relying on placeholder-only text,
    // and the group must be a <fieldset> with a <legend>.
    [Fact]
    public void Profile_AddressForm_EveryInputHasVisibleLabel()
    {
        SetupAuthenticated();
        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-profile-page']")));

        var fieldset = cut.Find("fieldset:has([data-testid='address-label'])");
        Assert.NotNull(fieldset.QuerySelector("legend"));

        var inputIds = new[]
        {
            "address-label", "address-line1", "address-line2",
            "address-city", "address-state", "address-postal"
        };

        foreach (var testId in inputIds)
        {
            var input = cut.Find($"[data-testid='{testId}']");
            var wrappingLabel = input.Closest("label");
            Assert.NotNull(wrappingLabel);

            // The label must have visible text content (not just a placeholder).
            var labelText = wrappingLabel.TextContent.Trim();
            Assert.False(string.IsNullOrWhiteSpace(labelText),
                $"Address input '{testId}' lacks a visible label.");
        }
    }

    [Fact]
    public void Profile_Addresses_RendersList_WithDefaultBadge()
    {
        SetupAuthenticated();
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto>
            {
                SampleAddress(AddressId, isDefault: true),
                SampleAddress(AddressId2, "Trabajo")
            }.AsReadOnly());

        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-row-{AddressId}']")));

        Assert.NotNull(cut.Find($"[data-testid='address-row-{AddressId2}']"));
        Assert.Contains("Predeterminada", cut.Markup);
        // The default address offers no "set default" button; the other one does.
        Assert.Empty(cut.FindAll($"[data-testid='address-set-default-{AddressId}']"));
        Assert.NotNull(cut.Find($"[data-testid='address-set-default-{AddressId2}']"));
    }

    [Fact]
    public async Task Profile_AddAddress_CallsCreate_AndReloads()
    {
        SetupAuthenticated();
        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-addresses']")));

        CustomerAddressRequest? captured = null;
        _addressService
            .Setup(s => s.CreateAsync(It.IsAny<CustomerAddressRequest>(), It.IsAny<CancellationToken>()))
            .Callback((CustomerAddressRequest r, CancellationToken _) => captured = r)
            .ReturnsAsync(SampleAddress(Guid.NewGuid()));

        cut.Find("[data-testid='address-label']").Input("Oficina");
        cut.Find("[data-testid='address-line1']").Input("Av Peru 456");
        cut.Find("[data-testid='address-city']").Input("Lima");
        cut.Find("[data-testid='address-state']").Input("Lima");
        cut.Find("[data-testid='address-default-checkbox']").Change(true);
        cut.Find("[data-testid='address-submit']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(captured));
        Assert.Equal("Oficina", captured!.Label);
        Assert.Equal("Av Peru 456", captured.Line1);
        Assert.True(captured.IsDefault);
        _addressService.Verify(s => s.CreateAsync(It.IsAny<CustomerAddressRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        // list refreshed after the action
        _addressService.Verify(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Profile_AddressSave_CsrfUnavailable_ShowsRetryHint_NotGenericMessage()
    {
        // bug-storefront-session-budgets-lockout: when the antiforgery budget is gone the
        // save never reaches the endpoint; the page must say why (retry hint), not the
        // generic "no se pudo guardar".
        SetupAuthenticated();
        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-addresses']")));

        _addressService
            .Setup(s => s.CreateAsync(It.IsAny<CustomerAddressRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerCsrfUnavailableException("Demasiados intentos. Intentá nuevamente en 60 segundos"));

        cut.Find("[data-testid='address-label']").Input("Oficina");
        cut.Find("[data-testid='address-line1']").Input("Av Peru 456");
        cut.Find("[data-testid='address-city']").Input("Lima");
        cut.Find("[data-testid='address-state']").Input("Lima");
        cut.Find("[data-testid='address-submit']").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "Demasiados intentos. Intentá nuevamente en 60 segundos",
            cut.Find("[data-testid='address-error']").TextContent.Trim()));
        Assert.DoesNotContain("No se pudo guardar la dirección", cut.Markup);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Profile_AddressSave_UnexpectedFailure_KeepsGenericMessage()
    {
        SetupAuthenticated();
        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='account-addresses']")));

        _addressService
            .Setup(s => s.CreateAsync(It.IsAny<CustomerAddressRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        cut.Find("[data-testid='address-label']").Input("Oficina");
        cut.Find("[data-testid='address-line1']").Input("Av Peru 456");
        cut.Find("[data-testid='address-city']").Input("Lima");
        cut.Find("[data-testid='address-state']").Input("Lima");
        cut.Find("[data-testid='address-submit']").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "No se pudo guardar la dirección.",
            cut.Find("[data-testid='address-error']").TextContent.Trim()));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Profile_EditAddress_PrefillsForm_AndCallsUpdate()
    {
        SetupAuthenticated();
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto> { SampleAddress(AddressId) }.AsReadOnly());

        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-row-{AddressId}']")));

        cut.Find($"[data-testid='address-edit-{AddressId}']").Click();
        Assert.Equal("Casa", cut.Find("[data-testid='address-label']").GetAttribute("value"));
        Assert.Equal("Av Siempre Viva 123", cut.Find("[data-testid='address-line1']").GetAttribute("value"));

        CustomerAddressRequest? captured = null;
        _addressService
            .Setup(s => s.UpdateAsync(AddressId, It.IsAny<CustomerAddressRequest>(), It.IsAny<CancellationToken>()))
            .Callback((Guid _, CustomerAddressRequest r, CancellationToken __) => captured = r)
            .ReturnsAsync(SampleAddress(AddressId));

        cut.Find("[data-testid='address-line1']").Input("Av Nueva 999");
        cut.Find("[data-testid='address-submit']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(captured));
        Assert.Equal("Av Nueva 999", captured!.Line1);
        // An edit never flips the default flag server-side through this form.
        Assert.False(captured.IsDefault);
        _addressService.Verify(s => s.UpdateAsync(AddressId, It.IsAny<CustomerAddressRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Profile_DeleteAddress_CallsDelete_AndReloads()
    {
        SetupAuthenticated();
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto> { SampleAddress(AddressId) }.AsReadOnly());

        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-row-{AddressId}']")));

        cut.Find($"[data-testid='address-delete-{AddressId}']").Click();

        cut.WaitForAssertion(() =>
            _addressService.Verify(s => s.DeleteAsync(AddressId, It.IsAny<CancellationToken>()), Times.Once));
        _addressService.Verify(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Profile_SetDefault_CallsSetDefault_AndReloads()
    {
        SetupAuthenticated();
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto>
            {
                SampleAddress(AddressId, isDefault: true),
                SampleAddress(AddressId2, "Trabajo")
            }.AsReadOnly());

        var cut = Render<MyProfile>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-row-{AddressId2}']")));

        cut.Find($"[data-testid='address-set-default-{AddressId2}']").Click();

        cut.WaitForAssertion(() =>
            _addressService.Verify(s => s.SetDefaultAsync(AddressId2, It.IsAny<CancellationToken>()), Times.Once));
        _addressService.Verify(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        await Task.CompletedTask;
    }

    // ── 3.3 orders ──

    [Fact]
    public void Orders_RendersRows_WithStoreLabels()
    {
        SetupAuthenticated();
        var order1 = SampleOrder(Guid.NewGuid(), "Mi Tienda", "mi-tienda");
        var order2 = SampleOrder(Guid.NewGuid(), "Otra Tienda", "otra-tienda", "Paid");
        _accountClient
            .Setup(c => c.GetOrdersAsync(1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<CustomerOrderDto>
            {
                Items = new List<CustomerOrderDto> { order1, order2 }.AsReadOnly(),
                Page = 1,
                PageSize = 10,
                TotalCount = 2
            });

        var cut = Render<MyOrders>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='order-row-{order1.Id}']")));
        Assert.Contains("Mi Tienda", cut.Markup);
        Assert.Contains("(mi-tienda)", cut.Markup);
        Assert.Contains("Otra Tienda", cut.Markup);
        Assert.Contains("Pagada", cut.Find($"[data-testid='order-status-{order2.Id}']").TextContent);
        // Full page loaded → no load-more control.
        Assert.Empty(cut.FindAll("[data-testid='orders-load-more']"));
    }

    [Fact]
    public async Task Orders_Pagination_LoadMoreAppendsNextPage()
    {
        SetupAuthenticated();
        var first = new List<CustomerOrderDto> { SampleOrder(Guid.NewGuid(), "A", "a") };
        var second = new List<CustomerOrderDto> { SampleOrder(Guid.NewGuid(), "B", "b") };
        _accountClient
            .Setup(c => c.GetOrdersAsync(1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<CustomerOrderDto> { Items = first.AsReadOnly(), Page = 1, PageSize = 10, TotalCount = 11 });
        _accountClient
            .Setup(c => c.GetOrdersAsync(2, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<CustomerOrderDto> { Items = second.AsReadOnly(), Page = 2, PageSize = 10, TotalCount = 11 });

        var cut = Render<MyOrders>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='orders-load-more']")));

        cut.Find("[data-testid='orders-load-more']").Click();

        var lastOrderId = second[0].Id;
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='order-row-{lastOrderId}']")));
        Assert.Contains("B", cut.Markup);
        _accountClient.Verify(c => c.GetOrdersAsync(2, 10, It.IsAny<CancellationToken>()), Times.Once);
        await Task.CompletedTask;
    }

    [Fact]
    public void Orders_EmptyHistory_ShowsEmptyState()
    {
        SetupAuthenticated();
        _accountClient
            .Setup(c => c.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<CustomerOrderDto> { Items = new List<CustomerOrderDto>().AsReadOnly(), Page = 1, PageSize = 10, TotalCount = 0 });

        var cut = Render<MyOrders>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='orders-empty']")));
        Assert.Empty(cut.FindAll("[data-testid^='order-row-']"));
    }

    // ── order detail + pay-now (spec-customer-order-detail-pay-145) ──

    private static readonly Guid DetailOrderId = Guid.NewGuid();
    private const string AllowedInitPoint = "https://www.mercadopago.com.ar/checkout/v1/redirect?pref_id=abc123";

    private static CustomerOrderDetailDto SampleDetail(
        string status = "PendingPayment",
        string paymentStatus = "Pending",
        string paymentMethod = "Card",
        string fulfillmentMethod = "Pickup",
        DateTimeOffset? paidAt = null) => new()
        {
            Id = DetailOrderId,
            StoreId = Guid.NewGuid(),
            StoreName = "Mi Tienda",
            StoreSubdomain = "mi-tienda",
            Status = status,
            PaymentStatus = paymentStatus,
            PaymentMethod = paymentMethod,
            FulfillmentMethod = fulfillmentMethod,
            ShippingAddressLine1 = fulfillmentMethod == "Delivery" ? "Av Siempre Viva 123" : null,
            City = fulfillmentMethod == "Delivery" ? "Lima" : null,
            StateOrProvince = fulfillmentMethod == "Delivery" ? "Lima" : null,
            PostalCode = fulfillmentMethod == "Delivery" ? "15001" : null,
            SubTotal = 22m,
            TaxTotal = 3.5m,
            Total = 25.5m,
            CreatedAt = DateTimeOffset.Parse("2026-10-10T12:00:00Z"),
            PaidAt = paidAt,
            Items =
        [
            new EcommerceOrderItemDto { ProductName = "Manzanas", Barcode = "777", UnitPrice = 10m, Quantity = 2m, LineSubTotal = 20m, LineTaxTotal = 3.5m, LineTotal = 23.5m },
            new EcommerceOrderItemDto { ProductName = "Pan", Barcode = "778", UnitPrice = 2m, Quantity = 1m, LineSubTotal = 2m, LineTaxTotal = 0m, LineTotal = 2m }
        ]
        };

    private void SetupDetail(CustomerOrderDetailDto detail)
    {
        SetupAuthenticated();
        _accountClient
            .Setup(c => c.GetOrderDetailAsync(DetailOrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(detail);
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    [Fact]
    public void Orders_RowsAreLinks_ToDetailPage()
    {
        SetupAuthenticated();
        var order = SampleOrder(DetailOrderId, "Mi Tienda", "mi-tienda");
        _accountClient
            .Setup(c => c.GetOrdersAsync(1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<CustomerOrderDto>
            {
                Items = new List<CustomerOrderDto> { order }.AsReadOnly(),
                Page = 1,
                PageSize = 10,
                TotalCount = 1
            });

        var cut = Render<MyOrders>();

        var row = cut.Find($"[data-testid='order-row-{DetailOrderId}']");
        Assert.Equal("a", row.TagName.ToLowerInvariant());
        Assert.Equal($"account/orders/{DetailOrderId}", row.GetAttribute("href"));
    }

    [Fact]
    public void OrderDetail_RendersItemsTotalsAndStatus()
    {
        SetupDetail(SampleDetail());

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-detail-total']")));
        Assert.Contains("Manzanas", cut.Markup);
        Assert.Contains("Pan", cut.Markup);
        Assert.Contains("Mi Tienda", cut.Markup);
        Assert.Equal("Pendiente de pago", cut.Find("[data-testid='order-detail-status']").TextContent.Trim());
        Assert.Contains("Retiro en tienda", cut.Markup);
        Assert.Contains("Tarjeta (Mercado Pago)", cut.Markup);
        // Default sample is a pending Card order: the pay affordance is offered.
        Assert.NotNull(cut.Find("[data-testid='order-pay-now']"));
    }

    [Fact]
    public async Task OrderDetail_PendingCard_PayNowNavigatesToInitPoint()
    {
        SetupDetail(SampleDetail());
        _accountClient
            .Setup(c => c.CreateOrderPaymentPreferenceAsync(DetailOrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentPreferenceResponse { InitPoint = AllowedInitPoint, PreferenceId = "pref-1" });

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-pay-now']")));

        cut.Find("[data-testid='order-pay-now']").Click();

        cut.WaitForAssertion(() => Assert.Contains(AllowedInitPoint, Nav.Uri));
        _accountClient.Verify(c => c.CreateOrderPaymentPreferenceAsync(DetailOrderId, It.IsAny<CancellationToken>()), Times.Once);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task OrderDetail_PendingCard_PayNowRejectsForeignInitPoint_ShowsError_NoNavigation()
    {
        // task-issue-42 defense in depth: an init_point from a non-allowlisted host is
        // never handed to NavigateTo — the page shows the error and stays put.
        SetupDetail(SampleDetail());
        _accountClient
            .Setup(c => c.CreateOrderPaymentPreferenceAsync(DetailOrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentPreferenceResponse { InitPoint = "https://evil.example/checkout/v1/redirect?pref_id=x" });

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-pay-now']")));

        cut.Find("[data-testid='order-pay-now']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-pay-error']")));
        Assert.DoesNotContain("evil.example", Nav.Uri);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task OrderDetail_CashOrder_ShowsCashCopy_NoPayButton()
    {
        // A cash order never offers the pay button (affordance matches the server rule);
        // the pay-at-pickup copy explains the flow instead.
        SetupDetail(SampleDetail(paymentMethod: "Cash"));

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-detail-total']")));
        Assert.Empty(cut.FindAll("[data-testid='order-pay-now']"));
        Assert.NotNull(cut.Find("[data-testid='order-detail-cash-copy']"));
        // The client is never asked for a preference on a cash order.
        _accountClient.Verify(c => c.CreateOrderPaymentPreferenceAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task OrderDetail_PayNow_ServerRejection_ShowsServerMessage_NoNavigation()
    {
        // The server refuses (e.g. the order stopped being payable between render and
        // click); the page surfaces the server's message verbatim and stays put.
        SetupDetail(SampleDetail());
        _accountClient
            .Setup(c => c.CreateOrderPaymentPreferenceAsync(DetailOrderId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerApiException("Este pedido ya no se puede pagar en línea."));

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-pay-now']")));

        cut.Find("[data-testid='order-pay-now']").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "Este pedido ya no se puede pagar en línea.",
            cut.Find("[data-testid='order-pay-error']").TextContent.Trim()));
        // The button is re-enabled after the failure so the shopper can retry once the
        // blocker is gone.
        Assert.Null(cut.Find("[data-testid='order-pay-now']").GetAttribute("disabled"));
        Assert.DoesNotContain("mercadopago", Nav.Uri, StringComparison.OrdinalIgnoreCase);
        await Task.CompletedTask;
    }

    [Fact]
    public void OrderDetail_PaidOrder_ShowsPaidState_NoPayNow()
    {
        SetupDetail(SampleDetail(status: "Paid", paymentStatus: "Paid", paidAt: DateTimeOffset.Parse("2026-10-10T14:00:00Z")));

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-detail-total']")));
        Assert.Empty(cut.FindAll("[data-testid='order-pay-now']"));
        Assert.Contains("Pagada", cut.Find("[data-testid='order-detail-status']").TextContent);
        Assert.Contains("Pagado el", cut.Markup);
    }

    [Fact]
    public void OrderDetail_UnknownOrForeignOrder_ShowsNotFoundState()
    {
        SetupAuthenticated();
        _accountClient
            .Setup(c => c.GetOrderDetailAsync(DetailOrderId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerApiException("Order not found.", 404));

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-detail-notfound']")));
        Assert.Empty(cut.FindAll("[data-testid='order-detail-error']"));
    }

    [Fact]
    public void OrderDetail_LoadFailure_ShowsErrorState_NotStuckLoading()
    {
        SetupAuthenticated();
        _accountClient
            .Setup(c => c.GetOrderDetailAsync(DetailOrderId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CustomerApiException("orders unavailable"));

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-detail-error']")));
        Assert.Empty(cut.FindAll("[data-testid='order-detail-loading']"));
    }

    [Fact]
    public void OrderDetail_DirectPageLoad_SessionRestoresAfterRender_LoadsOnce()
    {
        // Same bug-issue-59 race as MyOrders: on a hard load the session restoration can
        // complete AFTER the page initialized; the page must load exactly once through
        // the OnChange notification.
        var isAuthenticated = false;
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(() => isAuthenticated);

        var detail = SampleDetail();
        _accountClient
            .Setup(c => c.GetOrderDetailAsync(DetailOrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(detail);

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));

        _accountClient.Verify(
            c => c.GetOrderDetailAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);

        isAuthenticated = true;
        _customerSession.Raise(s => s.OnChange += null);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-detail-total']")));
        _accountClient.Verify(
            c => c.GetOrderDetailAsync(DetailOrderId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void OrderDetail_DeliveryOrder_ShowsShippingAddress()
    {
        SetupDetail(SampleDetail(fulfillmentMethod: "Delivery"));

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-detail-total']")));
        Assert.Contains("Envío a domicilio", cut.Markup);
        Assert.Contains("Av Siempre Viva 123", cut.Markup);
    }


    // #885: a rejected/cancelled MP payment leaves the card order Failed; the detail
    // page offers "Pagar ahora" again and the retry reaches the account endpoint.
    [Fact]
    public async Task OrderDetail_FailedCardPayment_ShowsPayNow_AndRetries()
    {
        SetupDetail(SampleDetail(status: "Failed", paymentStatus: "Failed"));
        _accountClient
            .Setup(c => c.CreateOrderPaymentPreferenceAsync(DetailOrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentPreferenceResponse { InitPoint = AllowedInitPoint, PreferenceId = "pref-retry" });

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-pay-now']")));

        cut.Find("[data-testid='order-pay-now']").Click();

        cut.WaitForAssertion(() => Assert.Contains(AllowedInitPoint, Nav.Uri));
        _accountClient.Verify(c => c.CreateOrderPaymentPreferenceAsync(DetailOrderId, It.IsAny<CancellationToken>()), Times.Once);
        await Task.CompletedTask;
    }

    // #885: a cancelled order with a failed payment is not retryable.
    [Fact]
    public void OrderDetail_CancelledOrderFailedPayment_NoPayNow()
    {
        SetupDetail(SampleDetail(status: "Cancelled", paymentStatus: "Failed"));

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-detail-total']")));
        Assert.Empty(cut.FindAll("[data-testid='order-pay-now']"));
    }

    // #885 (QA): a card order whose payment MP is reviewing shows no retry, only the review copy.
    [Fact]
    public void OrderDetail_PaymentInReview_NoPayNow_ShowsReviewCopy()
    {
        SetupDetail(SampleDetail() with { PaymentInReview = true });

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='order-detail-in-review-copy']")));
        Assert.Empty(cut.FindAll("[data-testid='order-pay-now']"));
        _accountClient.Verify(c => c.CreateOrderPaymentPreferenceAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Security P3 (#898): account back_urls land with MP return keys; strip the
    // shared PaymentReturnUrl set (same as storefront #887) so history/referrer
    // do not keep payment_id / preference_id / etc.
    [Fact]
    public void MyOrderDetail_StripsMercadoPagoReturnParams_KeepingUnrelated()
    {
        SetupAuthenticated();
        SetupDetail(SampleDetail());
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(
            $"/account/orders/{DetailOrderId}?paymentStatus=success&page=2"
            + "&collection_id=123&collection_status=approved&payment_id=456"
            + "&status=approved&external_reference={DetailOrderId}&payment_type=credit_card"
            + "&merchant_order_id=789&preference_id=pref-1&site_id=MLA"
            + "&processing_mode=aggregator&merchant_account_id=acc-1",
            forceLoad: false);

        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, DetailOrderId));

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("paymentStatus", nav.Uri);
            Assert.DoesNotContain("collection_id", nav.Uri);
            Assert.DoesNotContain("collection_status", nav.Uri);
            Assert.DoesNotContain("payment_id", nav.Uri);
            Assert.DoesNotContain("external_reference", nav.Uri);
            Assert.DoesNotContain("payment_type", nav.Uri);
            Assert.DoesNotContain("merchant_order_id", nav.Uri);
            Assert.DoesNotContain("preference_id", nav.Uri);
            Assert.DoesNotContain("site_id", nav.Uri);
            Assert.DoesNotContain("processing_mode", nav.Uri);
            Assert.DoesNotContain("merchant_account_id", nav.Uri);
            Assert.DoesNotContain("status=", nav.Uri);
            Assert.Contains("page=2", nav.Uri);
            Assert.Contains(DetailOrderId.ToString(), nav.Uri);
        });
    }

}
