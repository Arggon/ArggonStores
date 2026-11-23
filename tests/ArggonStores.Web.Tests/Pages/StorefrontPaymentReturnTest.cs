using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ArggonStores.Web.Tests.Common;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Pages;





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

                    TotalCount = 10 * 24,
                },
                false, false, null, false));
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private void NavigateTo(string relativeUri) => Nav.NavigateTo(relativeUri, forceLoad: false);

    private IRenderedComponent<Storefront> RenderStorefront(params StorefrontProductDto[] products)
    {
        SetupProducts(products.Length > 0 ? products : new[] { MakeProduct("Manzanas") });



        JSInterop.SetupVoid("sessionStorage.setItem", _ => true).SetVoidResult();
        JSInterop.SetupVoid("sessionStorage.removeItem", _ => true).SetVoidResult();
        JSInterop.SetupVoid("localStorage.removeItem", _ => true).SetVoidResult();
        return Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
    }






    [Fact]
    public void PaymentReturnQuery_WithUnresolvableOrder_ShowsNotFoundGuidance()
    {
        NavigateTo("/?orderId=not-a-guid&paymentStatus=success");

        var cut = RenderStorefront();



        cut.WaitForAssertion(() => Assert.Contains("No encontramos este pedido", cut.Markup));
        Assert.DoesNotContain("Pago confirmado", cut.Markup);
        Assert.DoesNotContain("Pedido creado", cut.Markup);
        Assert.DoesNotContain("Manzanas", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='order-confirmation-summary']"));


        Assert.Equal(
            "/marketplace/stores/mi-tienda",
            cut.Find("[data-testid='order-not-found-storefront-link']").GetAttribute("href"));
        Assert.Equal(
            "/account/orders",
            cut.Find("[data-testid='order-not-found-orders-link']").GetAttribute("href"));


        _storefrontService.Verify(s => s.GetOrderStatusAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);


        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("orderId", Nav.Uri);
            Assert.DoesNotContain("paymentStatus", Nav.Uri);
        });
    }









    [Theory]
    [InlineData("/?foo_orderId=abc-123")]
    [InlineData("/?foo_orderId=abc-123&foo_paymentStatus=approved")]
    [InlineData("/?foo_orderId=abc-123&paymentStatus=approved")]
    public void SimilarlyNamedQueryParams_DoNotTriggerPaymentReturnState(string relativeUri)
    {
        NavigateTo(relativeUri);

        var cut = RenderStorefront();


        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.DoesNotContain("Estado del pedido", cut.Markup);
        Assert.DoesNotContain("Pedido creado", cut.Markup);


        Assert.Contains("foo_orderId=abc-123", Nav.Uri);
        _storefrontService.Verify(s => s.GetOrderStatusAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }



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





        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string?>(), 2, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }





    [Fact]
    public void OrphanOrderIdWithoutPaymentStatus_StripsParam_NoPaymentReturnState_SingleLoad()
    {
        NavigateTo("/?orderId=abc-123");

        var cut = RenderStorefront();


        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.DoesNotContain("Estado del pedido", cut.Markup);
        Assert.DoesNotContain("Pedido creado", cut.Markup);


        cut.WaitForAssertion(() => Assert.DoesNotContain("orderId", Nav.Uri));



        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string?>(), 1, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _storefrontService.Verify(s => s.GetOrderStatusAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }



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







    [Theory]
    [InlineData("?paymentStatus=success")]
    [InlineData("?paymentStatus=")]
    [InlineData("?paymentStatus=%20")]
    public void OrphanPaymentStatusWithoutOrderId_StripsParam_NoPaymentReturnState_SingleLoad(string query)
    {
        NavigateTo($"/{query}");

        var cut = RenderStorefront();


        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.DoesNotContain("Estado del pedido", cut.Markup);
        Assert.DoesNotContain("Pedido creado", cut.Markup);
        Assert.DoesNotContain("No encontramos este pedido", cut.Markup);


        cut.WaitForAssertion(() => Assert.DoesNotContain("paymentStatus", Nav.Uri));



        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string?>(), 1, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _storefrontService.Verify(s => s.GetOrderStatusAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }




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


        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string?>(), 1, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }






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


        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("orderId", Nav.Uri);
            Assert.DoesNotContain("paymentStatus", Nav.Uri);
        });



        cut.Render();
        Assert.Contains("Estado del pedido", cut.Markup);
        _storefrontService.Verify(
            s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()),
            Times.Once);
    }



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

            Assert.DoesNotContain("status=", Nav.Uri);
            Assert.Contains("page=2", Nav.Uri);
        });
    }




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

        NavigateTo("/");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.Contains("Pago confirmado", cut.Markup));
        Assert.Single(cut.FindAll("[data-testid='order-confirmation-summary']"));
    }

}
