using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ArggonStores.Web.Tests.Common;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Pages;

// OpenSpec fix-storefront-payment-return-query-parsing, tasks 4.1–4.3: the
// Storefront page must parse the payment-return query params with exact keys
// (QueryHelpers.ParseQuery), and after processing must strip orderId/paymentStatus
// from the URL (keeping e.g. ?page) via a replace navigation.
public class StorefrontPaymentReturnTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IMarketplaceClientService> _marketplaceService;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;

    public StorefrontPaymentReturnTest()
    {
        _marketplaceService = new Mock<IMarketplaceClientService>();
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain },
                false, false, null, false));

        _storefrontService = new Mock<IStorefrontService>();
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                new List<StorefrontCategoryDto>(), false, false, null, false));
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicCartDto { Id = Guid.NewGuid() });

        _cartState = new Mock<IStorefrontCartState>();
        _cartState.Setup(c => c.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTotal()).Returns(0m);

        this.RegisterStorefrontServices(_marketplaceService.Object, _storefrontService.Object, _cartState.Object);
    }

    private void SetupProducts(params StorefrontProductDto[] items)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = items.ToList().AsReadOnly(),
                    PageSize = 24,
                    // Enough pages that a ?page=2 deep link survives the post-load clamp.
                    TotalCount = 10 * 24,
                },
                false, false, null, false));
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private void NavigateTo(string relativeUri) => Nav.NavigateTo(relativeUri, forceLoad: false);

    private IRenderedComponent<Storefront> RenderStorefront(params StorefrontProductDto[] products)
    {
        SetupProducts(products.Length > 0 ? products : new[] { MakeProduct("Manzanas") });
        // Designer P3 (#887): PersistPaymentReceiptAsync / Clear use sessionStorage.
        // Loose setItem/removeItem so resolve paths do not throw; restore tests set
        // getItem themselves (TryRestore catches a missing getItem as JSException).
        JSInterop.SetupVoid("sessionStorage.setItem", _ => true).SetVoidResult();
        JSInterop.SetupVoid("sessionStorage.removeItem", _ => true).SetVoidResult();
        JSInterop.SetupVoid("localStorage.removeItem", _ => true).SetVoidResult();
        return Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
    }

    // Task 4.1, revised by bug-storefront-payment-return-fake-success: an exact
    // `?orderId=...&paymentStatus=...` return enters the payment-return state and
    // cleans the URL, but when the order cannot be resolved (non-GUID id here, no
    // saved token) the page must NOT claim the order was paid nor render the
    // (empty) confirmation card — it guides the shopper to the storefront/orders.
    [Fact]
    public void PaymentReturnQuery_WithUnresolvableOrder_ShowsNotFoundGuidance()
    {
        NavigateTo("/?orderId=not-a-guid&paymentStatus=success");

        var cut = RenderStorefront();

        // The page swaps the catalog grid for the neutral not-found state — no
        // payment outcome is asserted from the query-string status.
        cut.WaitForAssertion(() => Assert.Contains("No encontramos este pedido", cut.Markup));
        Assert.DoesNotContain("Pago confirmado", cut.Markup);
        Assert.DoesNotContain("Pedido creado", cut.Markup);
        Assert.DoesNotContain("Manzanas", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='order-confirmation-summary']"));

        // Guidance links back to this storefront and to the shopper's orders.
        Assert.Equal(
            "/marketplace/stores/mi-tienda",
            cut.Find("[data-testid='order-not-found-storefront-link']").GetAttribute("href"));
        Assert.Equal(
            "/account/orders",
            cut.Find("[data-testid='order-not-found-orders-link']").GetAttribute("href"));

        // No saved token in localStorage → the order fetch is skipped.
        _storefrontService.Verify(s => s.GetOrderStatusAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        // The return params are still stripped from the URL.
        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("orderId", Nav.Uri);
            Assert.DoesNotContain("paymentStatus", Nav.Uri);
        });
    }

    // Task 4.2 (spec-storefront-payment-return-123, "Lookalike parameter key does
    // not match"): similarly-named query keys must NOT trigger the payment-return
    // state — parsing binds the exact `orderId`/`paymentStatus` keys only, so a URL
    // without the exact `orderId` never enters the return flow, no matter what
    // other params accompany the lookalike. The lookalike key itself survives
    // untouched; the exact lone `paymentStatus` in the third row IS stripped by the
    // mirrored orphan rule (task-strip-orphan-paymentstatus-param) — without ever
    // entering the return state.
    [Theory]
    [InlineData("/?foo_orderId=abc-123")]                            // spec scenario: lookalike orderId alone
    [InlineData("/?foo_orderId=abc-123&foo_paymentStatus=approved")] // both return keys lookalike
    [InlineData("/?foo_orderId=abc-123&paymentStatus=approved")]     // lookalike orderId beside the exact paymentStatus (lone status stripped)
    public void SimilarlyNamedQueryParams_DoNotTriggerPaymentReturnState(string relativeUri)
    {
        NavigateTo(relativeUri);

        var cut = RenderStorefront();

        // Catalog grid renders instead of the order confirmation.
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.DoesNotContain("Estado del pedido", cut.Markup);
        Assert.DoesNotContain("Pedido creado", cut.Markup);

        // URL must be left untouched: nothing to clean up.
        Assert.Contains("foo_orderId=abc-123", Nav.Uri);
        _storefrontService.Verify(s => s.GetOrderStatusAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Task 4.3: after processing a return, the URL is rewritten without
    // orderId/paymentStatus while other params (page=2) survive the cleanup.
    [Fact]
    public void PaymentReturn_NavigatesToCleanUrl_KeepingOtherParams()
    {
        NavigateTo("/?orderId=abc-123&paymentStatus=approved&page=2");

        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("No encontramos este pedido", cut.Markup));

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("orderId", Nav.Uri);
            Assert.DoesNotContain("paymentStatus", Nav.Uri);
            Assert.Contains("page=2", Nav.Uri);
        });

        // The grid honors the surviving ?page=2 deep link with exactly one load:
        // the cleanup's replace navigation is same-page (?page=2 both before and
        // after), so HandleLocationChanged stays out of the way (bug-issue-66
        // regression guard: the URL cleanup must not reload products).
        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string?>(), 2, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Bug-issue-66 (orphan orderId): `?orderId=X` WITHOUT paymentStatus was never
    // a payment return — the page must NOT enter any payment-return state, must
    // strip the orphan param from the URL (shareable URL), and must load products
    // exactly once (the replace navigation is same-page → no extra reload).
    [Fact]
    public void OrphanOrderIdWithoutPaymentStatus_StripsParam_NoPaymentReturnState_SingleLoad()
    {
        NavigateTo("/?orderId=abc-123");

        var cut = RenderStorefront();

        // Catalog grid renders — no payment-return confirmation of either flavor.
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.DoesNotContain("Estado del pedido", cut.Markup);
        Assert.DoesNotContain("Pedido creado", cut.Markup);

        // URL rewritten without the orphan orderId.
        cut.WaitForAssertion(() => Assert.DoesNotContain("orderId", Nav.Uri));

        // Exactly one products load: the cleanup replace-navigation must not
        // trigger a second one, and no order-status lookup ever runs.
        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string?>(), 1, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _storefrontService.Verify(s => s.GetOrderStatusAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Bug-issue-66: the orphan strip reuses the payment-return cleanup URL shape —
    // unrelated params (page=2) survive, and the deep-link page still loads once.
    [Fact]
    public void OrphanOrderId_StripsParam_KeepingOtherParams_SingleLoad()
    {
        NavigateTo("/?orderId=abc-123&page=2");

        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.DoesNotContain("Estado del pedido", cut.Markup);

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("orderId", Nav.Uri);
            Assert.Contains("page=2", Nav.Uri);
        });

        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string?>(), 2, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Mirrored bug-issue-66 (orphan paymentStatus): `?paymentStatus=...` WITHOUT an
    // orderId was never a payment return — the gateway appends the pair together —
    // whatever the value (recognized, empty, whitespace). The page must NOT enter
    // any payment-return state (no confirmation of either flavor, no order lookup),
    // must strip the orphan param from the URL (shareable URL), and must load
    // products exactly once (the replace navigation is same-page → no extra reload).
    [Theory]
    [InlineData("?paymentStatus=success")]
    [InlineData("?paymentStatus=")]     // empty value: no recognizable status
    [InlineData("?paymentStatus=%20")]  // whitespace value: ditto
    public void OrphanPaymentStatusWithoutOrderId_StripsParam_NoPaymentReturnState_SingleLoad(string query)
    {
        NavigateTo($"/{query}");

        var cut = RenderStorefront();

        // Catalog grid renders — no payment-return confirmation, no not-found guidance.
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.DoesNotContain("Estado del pedido", cut.Markup);
        Assert.DoesNotContain("Pedido creado", cut.Markup);
        Assert.DoesNotContain("No encontramos este pedido", cut.Markup);

        // URL rewritten without the orphan paymentStatus.
        cut.WaitForAssertion(() => Assert.DoesNotContain("paymentStatus", Nav.Uri));

        // Exactly one products load: the cleanup replace-navigation must not
        // trigger a second one, and no order-status lookup ever runs.
        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string?>(), 1, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _storefrontService.Verify(s => s.GetOrderStatusAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Mirrored bug-issue-66: the orphan-paymentStatus strip reuses the payment-return
    // cleanup URL shape — unrelated params (page=2) survive, and the deep-link page
    // still loads once.
    [Fact]
    public void OrphanPaymentStatus_StripsParam_KeepingOtherParams_SingleLoad()
    {
        NavigateTo("/?paymentStatus=failed&page=2");

        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.DoesNotContain("Estado del pedido", cut.Markup);
        Assert.DoesNotContain("No encontramos este pedido", cut.Markup);

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("paymentStatus", Nav.Uri);
            Assert.Contains("page=2", Nav.Uri);
        });

        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string?>(), 2, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // An unrecognizable paymentStatus value (empty/whitespace) behaves like an
    // absent param: `?orderId=X&paymentStatus=` is exactly the bug-issue-66
    // orphan-orderId URL — no payment-return state, both params stripped, and a
    // single products load.
    [Theory]
    [InlineData("?orderId=abc-123&paymentStatus=")]
    [InlineData("?orderId=abc-123&paymentStatus=%20")]
    public void EmptyPaymentStatusWithOrderId_BehavesAsOrphanOrderId_SingleLoad(string query)
    {
        NavigateTo($"/{query}");

        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.DoesNotContain("Estado del pedido", cut.Markup);
        Assert.DoesNotContain("Pedido creado", cut.Markup);
        Assert.DoesNotContain("No encontramos este pedido", cut.Markup);

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("orderId", Nav.Uri);
            Assert.DoesNotContain("paymentStatus", Nav.Uri);
        });

        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string?>(), 1, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _storefrontService.Verify(s => s.GetOrderStatusAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Mirrored bug-issue-66 on the SPA path: a navigation to a status-only
    // storefront URL after initial render must not enter the return state and must
    // clean the URL, mirroring SpaNavigationWithReturnParams for the paired case.
    [Fact]
    public void SpaNavigationWithOrphanPaymentStatus_DoesNotEnterReturnState_StripsParam()
    {
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        NavigateTo("/?paymentStatus=success");

        cut.WaitForAssertion(() => Assert.DoesNotContain("paymentStatus", Nav.Uri));
        Assert.Contains("Manzanas", cut.Markup);
        Assert.DoesNotContain("Estado del pedido", cut.Markup);
        Assert.DoesNotContain("No encontramos este pedido", cut.Markup);
        _storefrontService.Verify(s => s.GetOrderStatusAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        // The cleanup is same-page (page stays 1) → no second products load.
        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string?>(), 1, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Change task 3.2 (design D3): the return params are evaluated on every
    // navigation, not only the initial load — an SPA navigation to the storefront
    // URL carrying ?orderId&paymentStatus after initial render must enter the
    // payment-return state, exactly once (no re-processing on the replace
    // navigation or subsequent re-renders).
    [Fact]
    public void SpaNavigationWithReturnParams_EntersPaymentReturnState_ExactlyOnce()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto { Id = orderId, OrderToken = "tok-123", PaymentStatus = "approved" },
                false, false, null, false));

        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        NavigateTo($"/?orderId={orderId}&paymentStatus=approved");

        cut.WaitForAssertion(() => Assert.Contains("Estado del pedido", cut.Markup));
        Assert.DoesNotContain("Manzanas", cut.Markup);

        // Cleanup strips both params (replace navigation, no history entry).
        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("orderId", Nav.Uri);
            Assert.DoesNotContain("paymentStatus", Nav.Uri);
        });

        // Once-only: extra renders after the URL was cleaned must not re-process
        // the same return — the order-status fetch happened exactly one time.
        cut.Render();
        Assert.Contains("Estado del pedido", cut.Markup);
        _storefrontService.Verify(
            s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Designer P3 (#887): Paid keeps the order token so a hard refresh of the
    // cleaned URL can restore the confirmation (with the session receipt).
    [Fact]
    public void PaymentReturnWithPaidStatus_KeepsOrderToken_AndStoresReceipt()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        JSInterop.SetupVoid("sessionStorage.setItem", _ => true).SetVoidResult();
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto { Id = orderId, OrderToken = "tok-123", PaymentStatus = "Paid" },
                false, false, null, false));

        NavigateTo($"/?orderId={orderId}&paymentStatus=approved");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Pago confirmado", cut.Markup));
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "localStorage.removeItem");
        cut.WaitForAssertion(() =>
        {
            var set = JSInterop.Invocations["sessionStorage.setItem"].ToList();
            Assert.Contains(set, inv =>
                Assert.IsType<string>(inv.Arguments[0]).Contains("storefront_payment_receipt_")
                && Assert.IsType<string>(inv.Arguments[1]) == orderId.ToString());
        });
    }

    // Issue #64: a non-terminal status (pending/authorized) must KEEP the token —
    // the shopper may still pay, and the post-payment return of this same order
    // needs it for the status lookup.
    [Theory]
    [InlineData("Pending")]
    [InlineData("Authorized")]
    public void PaymentReturnWithNonTerminalStatus_KeepsOrderTokenInLocalStorage(string paymentStatus)
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        JSInterop.SetupVoid("sessionStorage.setItem", _ => true).SetVoidResult();
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto { Id = orderId, OrderToken = "tok-123", PaymentStatus = paymentStatus },
                false, false, null, false));

        NavigateTo($"/?orderId={orderId}&paymentStatus=pending");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Estado del pedido", cut.Markup));
        _storefrontService.Verify(
            s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()), Times.Once);

        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "localStorage.removeItem");
    }

    // Issue #64: other terminal spellings (Failed/Refunded/Cancelled) also consume
    // the token.
    [Theory]
    [InlineData("Failed")]
    [InlineData("Refunded")]
    [InlineData("Cancelled")]
    public void PaymentReturnWithOtherTerminalStatuses_RemoveOrderToken(string paymentStatus)
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        JSInterop.SetupVoid("sessionStorage.setItem", _ => true).SetVoidResult();
        JSInterop.SetupVoid("sessionStorage.removeItem", _ => true).SetVoidResult();
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto { Id = orderId, OrderToken = "tok-123", PaymentStatus = paymentStatus },
                false, false, null, false));

        NavigateTo($"/?orderId={orderId}&paymentStatus=failed");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Estado del pedido", cut.Markup));

        cut.WaitForAssertion(() =>
        {
            var invocations = JSInterop.Invocations["localStorage.removeItem"].ToList();
            Assert.Single(invocations);
            Assert.Equal(tokenKey, Assert.IsType<string>(invocations[0].Arguments[0]));
        });
    }

    // ── Unresolvable return paths (bug-storefront-payment-return-fake-success) ──

    // A well-formed but unknown orderId with no saved `order_token_{id}` is
    // unresolvable too: the lookup is skipped, the URL is cleaned, and the page
    // shows the neutral guidance — never a paid confirmation.
    [Fact]
    public void PaymentReturn_UnknownGuidWithoutSavedToken_ShowsNotFoundGuidance()
    {
        var orderId = Guid.NewGuid();

        NavigateTo($"/?orderId={orderId}&paymentStatus=success");

        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("No encontramos este pedido", cut.Markup));
        Assert.DoesNotContain("Pago confirmado", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='order-confirmation-summary']"));

        _storefrontService.Verify(s => s.GetOrderStatusAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("orderId", Nav.Uri);
            Assert.DoesNotContain("paymentStatus", Nav.Uri);
        });
    }

    // A saved token that resolves no order (expired, revoked...) logs a warning
    // and falls back to the guidance: the query-string `success` must never
    // become a paid confirmation for an order the app could not load.
    [Fact]
    public void PaymentReturn_SavedTokenResolvesNoOrder_ShowsGuidanceAndLogsWarning()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(null, false, false, null, false));
        var logger = new Mock<ILogger<Storefront>>();
        Services.AddSingleton<ILogger<Storefront>>(logger.Object);

        NavigateTo($"/?orderId={orderId}&paymentStatus=success");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("No encontramos este pedido", cut.Markup));
        Assert.DoesNotContain("Pago confirmado", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='order-confirmation-summary']"));

        _storefrontService.Verify(
            s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()), Times.Once);
        logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    // A failed order-status lookup (exception) keeps the current spec-123
    // no-error rule: the shopper sees the neutral guidance, the failure is only
    // logged as a warning, and even a `failed` query status must not fabricate a
    // failed confirmation for an order the app could not load.
    [Fact]
    public void PaymentReturn_OrderStatusLookupThrows_ShowsGuidanceAndLogsWarning()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("lookup failed"));
        var logger = new Mock<ILogger<Storefront>>();
        Services.AddSingleton<ILogger<Storefront>>(logger.Object);

        NavigateTo($"/?orderId={orderId}&paymentStatus=failed");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("No encontramos este pedido", cut.Markup));
        Assert.DoesNotContain("No se pudo cobrar", cut.Markup);
        Assert.DoesNotContain("Pago confirmado", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='order-confirmation-summary']"));

        logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);

        cut.WaitForAssertion(() => Assert.DoesNotContain("orderId", Nav.Uri));
    }

    // Regression guard for the "real returns keep their behavior" side: a saved
    // token that resolves the order still renders the confirmation with the
    // order's authoritative (paid) status and its details.
    [Fact]
    public void PaymentReturn_ResolvedOrder_StillShowsPaidConfirmation()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto
                {
                    Id = orderId,
                    OrderToken = "tok-123",
                    Status = "Paid",
                    PaymentStatus = "Paid",
                    Total = 150m,
                },
                false, false, null, false));

        NavigateTo($"/?orderId={orderId}&paymentStatus=success");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Pago confirmado", cut.Markup));
        Assert.DoesNotContain("No encontramos este pedido", cut.Markup);
        Assert.Single(cut.FindAll("[data-testid='order-confirmation-summary']"));
        Assert.Contains(orderId.ToString()[..8], cut.Markup);
    }

    // #885 + Designer P1 (#907): Failed return still offers Pagar ahora with the
    // stored token. Pending after return is confirming (Actualizar), not PayNow.
    [Fact]
    public void PaymentReturn_FailedPayNowRetry_UsesStoredToken()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-885");
        JSInterop.SetupVoid("localStorage.removeItem", _ => true).SetVoidResult();
        JSInterop.SetupVoid("sessionStorage.setItem", _ => true).SetVoidResult();
        JSInterop.SetupVoid("sessionStorage.removeItem", _ => true).SetVoidResult();
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-885", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto { Id = orderId, Status = "Failed", PaymentStatus = "Failed", Total = 10m },
                false, false, null, false));
        _storefrontService
            .Setup(s => s.CreatePaymentPreferenceAsync(orderId, "tok-885", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentPreferenceResponse
            {
                InitPoint = "https://www.mercadopago.com.ar/checkout/v1/redirect?pref_id=retry-885",
                PreferenceId = "retry-885"
            });

        NavigateTo($"/?orderId={orderId}&paymentStatus=failure");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Pagar ahora", cut.Markup));
        cut.FindAll("button").First(b => b.TextContent.Contains("Pagar ahora")).Click();

        cut.WaitForAssertion(() => Assert.Contains("pref_id=retry-885", Nav.Uri));
        Assert.DoesNotContain("Error inesperado", cut.Markup);
        _storefrontService.Verify(
            s => s.CreatePaymentPreferenceAsync(orderId, "tok-885", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void PaymentReturn_Pending_HidesPayNow_ShowsActualizar()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-885");
        JSInterop.SetupVoid("sessionStorage.setItem", _ => true).SetVoidResult();
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-885", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto { Id = orderId, Status = "PendingPayment", PaymentStatus = "Pending", Total = 10m },
                false, false, null, false));

        NavigateTo($"/?orderId={orderId}&paymentStatus=pending");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Estamos confirmando tu pago", cut.Markup));
        Assert.Contains("Actualizar", cut.Markup);
        Assert.DoesNotContain("Pagar ahora", cut.Markup);
    }
    // Security P3 (#887): Mercado Pago appends its own return keys (collection_id,
    // payment_id, preference_id, …) alongside our orderId/paymentStatus. Cleanup
    // must strip the full set so a shared URL cannot look like a paid return,
    // while keeping unrelated params (page=2).
    [Fact]
    public void PaymentReturn_StripsAllMercadoPagoReturnParams_KeepingUnrelated()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto
                {
                    Id = orderId,
                    OrderToken = "tok-123",
                    PaymentStatus = "Paid",
                    Total = 10m,
                },
                false, false, null, false));

        NavigateTo(
            $"/?orderId={orderId}&paymentStatus=success&page=2"
            + "&collection_id=123&collection_status=approved&payment_id=456"
            + "&status=approved&external_reference={orderId}&payment_type=credit_card"
            + "&merchant_order_id=789&preference_id=pref-1&site_id=MLA"
            + "&processing_mode=aggregator&merchant_account_id=acc-1");

        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Pago confirmado", cut.Markup));
        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("orderId", Nav.Uri);
            Assert.DoesNotContain("paymentStatus", Nav.Uri);
            Assert.DoesNotContain("collection_id", Nav.Uri);
            Assert.DoesNotContain("collection_status", Nav.Uri);
            Assert.DoesNotContain("payment_id", Nav.Uri);
            Assert.DoesNotContain("external_reference", Nav.Uri);
            Assert.DoesNotContain("payment_type", Nav.Uri);
            Assert.DoesNotContain("merchant_order_id", Nav.Uri);
            Assert.DoesNotContain("preference_id", Nav.Uri);
            Assert.DoesNotContain("site_id", Nav.Uri);
            Assert.DoesNotContain("processing_mode", Nav.Uri);
            Assert.DoesNotContain("merchant_account_id", Nav.Uri);
            // bare "status=" is an MP key; page must survive
            Assert.DoesNotContain("status=", Nav.Uri);
            Assert.Contains("page=2", Nav.Uri);
        });
    }

    // Security P3 (#887): once the order is resolved, a null/empty persisted
    // PaymentStatus must never show the paid banner just because the query said
    // success — trust only server state.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void PaymentReturn_ResolvedOrder_NullOrEmptyDbPaymentStatus_DoesNotShowPaidFromQuery(string? dbPaymentStatus)
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        JSInterop.SetupVoid("sessionStorage.setItem", _ => true).SetVoidResult();
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto
                {
                    Id = orderId,
                    OrderToken = "tok-123",
                    PaymentStatus = dbPaymentStatus!,
                    Total = 10m,
                },
                false, false, null, false));

        NavigateTo($"/?orderId={orderId}&paymentStatus=success");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Estado del pedido", cut.Markup));
        Assert.DoesNotContain("Pago confirmado", cut.Markup);
        Assert.DoesNotContain("No se pudo cobrar", cut.Markup);
        Assert.Contains("Estamos confirmando tu pago", cut.Markup);
        Assert.Contains("Actualizar", cut.Markup);
        Assert.DoesNotContain("Pagar ahora", cut.Markup);
        Assert.Single(cut.FindAll("[data-testid='order-confirmation-summary']"));
    }


    // Designer P1 (#887): pending DB status after return is confirming, not checkout.
    [Fact]
    public void PaymentReturn_ResolvedPending_ShowsConfirmingCopy_HidesPayNow()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        JSInterop.SetupVoid("sessionStorage.setItem", _ => true).SetVoidResult();
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto
                {
                    Id = orderId,
                    OrderToken = "tok-123",
                    PaymentStatus = "Pending",
                    Total = 10m,
                },
                false, false, null, false));

        NavigateTo($"/?orderId={orderId}&paymentStatus=success");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Estamos confirmando tu pago", cut.Markup));
        Assert.Contains("Actualizar", cut.Markup);
        Assert.DoesNotContain("Pagar ahora", cut.Markup);
        Assert.DoesNotContain("Pago confirmado", cut.Markup);
    }

    // Designer P3 (#887): cleaned URL + hard remount restores via session receipt + token.
    [Fact]
    public void PaymentReturn_HardRefreshOfCleanedUrl_RestoresConfirmationFromReceipt()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        var receiptKey = $"storefront_payment_receipt_{Subdomain}";
        JSInterop.Setup<string>("sessionStorage.getItem", receiptKey).SetResult(orderId.ToString());
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto
                {
                    Id = orderId,
                    OrderToken = "tok-123",
                    PaymentStatus = "Paid",
                    Status = "Paid",
                    Total = 10m,
                },
                false, false, null, false));

        NavigateTo("/"); // cleaned URL — no return params
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Pago confirmado", cut.Markup));
        Assert.Single(cut.FindAll("[data-testid='order-confirmation-summary']"));
    }

}
