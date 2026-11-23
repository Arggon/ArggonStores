using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Pages;












public class StorefrontCartAddFeedbackTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedItems = new();
    private bool _isSyncing;
    private CartLineError? _cartError;
    private readonly ToastService _toastService = new();
    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly Mock<IMarketplaceClientService> _marketplaceService = new();

    public StorefrontCartAddFeedbackTest()
    {
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain },
                false, false, null, false));

        _cartState = new Mock<IStorefrontCartState>();
        _cartState.Setup(c => c.Items).Returns(_trackedItems.AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.CartError).Returns(() => _cartError);
        _cartState.Setup(c => c.IsSyncing).Returns(() => _isSyncing);
        _cartState.Setup(c => c.GetSubTotal()).Returns(() => _trackedItems.Sum(i => i.UnitPrice * i.Quantity));
        _cartState.Setup(c => c.GetTaxTotal()).Returns(() => _trackedItems.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate));
        _cartState.Setup(c => c.GetTotal()).Returns(() =>
            _trackedItems.Sum(i => i.UnitPrice * i.Quantity) +
            _trackedItems.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate));
        _cartState.Setup(c => c.AddItem(It.IsAny<StorefrontProductDto>()))
            .Callback<StorefrontProductDto>(p =>
            {
                var step = CartItem.QuantityGridFor(p.UnitType);
                var existing = _trackedItems.FirstOrDefault(i => i.ProductId == p.Id);
                if (existing is not null)
                    existing.Quantity += step;
                else
                    _trackedItems.Add(new CartItem
                    {
                        ProductId = p.Id,
                        ProductName = p.Name,
                        UnitPrice = p.Price,
                        TaxRate = p.TaxRate,
                        Quantity = step,
                        UnitType = p.UnitType
                    });
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns(Task.FromResult(CartAddOutcome.Added));



        _cartState.Setup(c => c.AddItem(It.IsAny<StorefrontProductDto>(), It.IsAny<decimal>()))
            .Callback<StorefrontProductDto, decimal>((p, quantity) =>
            {
                var existing = _trackedItems.FirstOrDefault(i => i.ProductId == p.Id);
                if (existing is not null)
                    existing.Quantity += quantity;
                else
                    _trackedItems.Add(new CartItem
                    {
                        ProductId = p.Id,
                        ProductName = p.Name,
                        UnitPrice = p.Price,
                        TaxRate = p.TaxRate,
                        Quantity = quantity,
                        UnitType = p.UnitType
                    });
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns(Task.FromResult(CartAddOutcome.Added));



        this.RegisterStorefrontServices(_marketplaceService.Object, _storefrontService.Object,
            cartState: _cartState.Object, toastService: _toastService);
    }

    private void SetupProducts(params StorefrontProductDto[] products)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = products.ToList().AsReadOnly(),
                    TotalCount = products.Length,
                    PageSize = 24,
                },
                false, false, null, false));
    }

    private IRenderedComponent<Storefront> RenderWithProducts(params StorefrontProductDto[] products)
    {
        SetupProducts(products);
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains(products[0].Name, cut.Markup));
        return cut;
    }

    private void AddProduct(IRenderedComponent<Storefront> cut, StorefrontProductDto product)
        => cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();



    [Fact]
    public void UnitAdd_ShowsSuccessToast_LiveRegionAnnouncesCartCountNotToastText()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);

        cut.WaitForAssertion(() =>
        {
            var toast = cut.Find("[data-testid='toast-host'] div[role='status']");
            Assert.Contains("Producto agregado al carrito", toast.TextContent);
        });



        var status = cut.Find("[data-testid='cart-live-region'] span[role='status']");
        Assert.Contains("Carrito: 1 artículo.", status.TextContent);
        Assert.DoesNotContain("Producto agregado al carrito", status.TextContent);


        cut.WaitForAssertion(() => Assert.Contains("1", cut.Find("aside").TextContent));
    }



    [Fact]
    public void WeightModalConfirm_ShowsSuccessToast()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 10m, unitType: "Weight", availableStock: 5);
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);
        StorefrontTestFixtures.EnterWeight(cut, "1.5");
        cut.Find("[data-testid='storefront-weight-modal-confirm']").Click();

        cut.WaitForAssertion(() =>
        {
            var toast = cut.Find("[data-testid='toast-host'] div[role='status']");
            Assert.Contains("Producto agregado al carrito", toast.TextContent);
            Assert.Contains("Manzanas", cut.Find("aside").TextContent);
        });
    }



    [Fact]
    public void RapidSuccessiveAdds_SingleActiveToast_SequenceChanges_NoDuplicateAnnouncement()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);
        cut.WaitForAssertion(() => Assert.Contains("Producto agregado al carrito", cut.Markup));
        var firstSequence = _toastService.Current!.Sequence;

        AddProduct(cut, product);

        cut.WaitForAssertion(() =>
        {

            Assert.True(_toastService.Current!.Sequence > firstSequence);


            Assert.Single(cut.FindAll("[data-testid='toast-host'] div[role='status']"));




            Assert.Single(cut.FindAll("[data-testid='cart-live-region'] span[role='status']"));
            var status = cut.Find("[data-testid='cart-live-region'] span[role='status']");
            Assert.Contains("Carrito: 1 artículo.", status.TextContent);
            Assert.DoesNotContain("Producto agregado al carrito", status.TextContent);
        });
    }

    [Fact]
    public void ToastDismissed_ToastGone_LiveRegionDoesNotRepeatToastText()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);
        cut.WaitForAssertion(() => Assert.Contains("Producto agregado al carrito", cut.Markup));



        _toastService.Dismiss();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[data-testid='toast-host'] div[role='status']"));
            var status = cut.Find("[data-testid='cart-live-region'] span[role='status']");
            Assert.DoesNotContain("Producto agregado al carrito", status.TextContent);
        });
    }



    [Fact]
    public void SyncInProgress_IndicatorVisible_IdleAgain_IndicatorGone()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);


        _isSyncing = true;
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
        {
            var indicator = cut.Find("[data-testid='cart-sync-indicator']");
            Assert.Equal("status", indicator.GetAttribute("role"));
            Assert.Contains("Guardando", indicator.TextContent);
        });


        _isSyncing = false;
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
            Assert.Empty(cut.FindAll("[data-testid='cart-sync-indicator']")));
    }



    [Fact]
    public void SyncFailed_BannerVisible_IndicatorHidden()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        _cartError = new CartLineError(
            Code: "cart-sync-failed",
            DisplayMessage: "No pudimos guardar tu carrito. Intentalo de nuevo.",
            ServerQuantity: null);
        _isSyncing = false;
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
        {
            var banner = cut.Find("[data-testid='cart-level-error']");
            Assert.Contains("No pudimos guardar tu carrito", banner.TextContent);
            Assert.Empty(cut.FindAll("[data-testid='cart-sync-indicator']"));
        });
    }









    [Fact]
    public void UnitAdd_RefusedByReservedStock_ShowsExactlyOneErrorToast_NeverSuccess()
    {





        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", availableStock: 4);
        _trackedItems.Add(new CartItem
        {
            ProductId = product.Id,
            ProductName = product.Name,
            UnitPrice = product.Price,
            TaxRate = product.TaxRate,
            Quantity = product.AvailableStock,
            UnitType = product.UnitType
        });
        var cut = RenderWithProducts(product);

        _cartState.Setup(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)))
            .Returns(Task.FromResult(CartAddOutcome.OutOfStock));

        AddProduct(cut, product);

        cut.WaitForAssertion(() =>
        {

            var alert = cut.Find("[data-testid='toast-host'] div[role='alert']");
            Assert.Contains("Producto sin stock", alert.TextContent);
            Assert.Empty(cut.FindAll("[data-testid='toast-host'] div[role='status']"));




            Assert.Equal(1L, _toastService.Current!.Sequence);



            Assert.Single(cut.FindAll($"[data-testid='cart-line-{product.Id}']"));
        });
    }

    [Fact]
    public void UnitAdd_GateRefusesAgainstPrediction_CorrectsToastToError()
    {






        var product = StorefrontTestFixtures.MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        _cartState.Setup(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)))
            .Returns(Task.FromResult(CartAddOutcome.OutOfStock));

        AddProduct(cut, product);

        cut.WaitForAssertion(() =>
        {

            var alert = cut.Find("[data-testid='toast-host'] div[role='alert']");
            Assert.Contains("Producto sin stock", alert.TextContent);
            Assert.Empty(cut.FindAll("[data-testid='toast-host'] div[role='status']"));


            Assert.DoesNotContain(product.Name, cut.Find("aside").TextContent);
        });
    }

    [Fact]
    public void WeightModalConfirm_Refused_ShowsErrorToast_ModalStaysOpen()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 10m, unitType: "Weight", availableStock: 5);
        var cut = RenderWithProducts(product);



        _cartState.Setup(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id), It.IsAny<decimal>()))
            .Returns(Task.FromResult(CartAddOutcome.OutOfStock));

        AddProduct(cut, product);
        StorefrontTestFixtures.EnterWeight(cut, "1.5");
        cut.Find("[data-testid='storefront-weight-modal-confirm']").Click();

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[data-testid='toast-host'] div[role='alert']");
            Assert.Contains("Producto sin stock", alert.TextContent);
            Assert.Empty(cut.FindAll("[data-testid='toast-host'] div[role='status']"));



            Assert.NotNull(cut.Find("[data-testid='storefront-weight-modal']"));
            Assert.DoesNotContain("Manzanas", cut.Find("aside").TextContent);
        });
    }








    [Fact]
    public void WeightModal_OpenedBlocked_ConvergesLineSnapshot()
    {



        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 10m, unitType: "Weight", availableStock: 5);
        _trackedItems.Add(new CartItem
        {
            ProductId = product.Id,
            ProductName = product.Name,
            UnitPrice = product.Price,
            TaxRate = product.TaxRate,
            Quantity = 5m,
            UnitType = CartItem.UnitTypeWeight,
            Stock = 185m
        });
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);



        _cartState.Verify(c => c.RefreshStockSnapshot(It.Is<StorefrontProductDto>(p => p.Id == product.Id)), Times.Once);
        _cartState.Verify(c => c.AddItem(It.IsAny<StorefrontProductDto>(), It.IsAny<decimal>()), Times.Never);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='storefront-weight-modal']")));
    }

    [Fact]
    public void WeightModal_OpenedWithRemainder_DoesNotConverge()
    {



        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 10m, unitType: "Weight", availableStock: 5);
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='storefront-weight-modal']")));

        _cartState.Verify(c => c.RefreshStockSnapshot(It.IsAny<StorefrontProductDto>()), Times.Never);
    }

    [Fact]
    public void UnitAdd_RefusedByPrediction_FunnelsIntoAddItem_NeverConvergesDirectly()
    {




        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", availableStock: 4);
        _trackedItems.Add(new CartItem
        {
            ProductId = product.Id,
            ProductName = product.Name,
            UnitPrice = product.Price,
            TaxRate = product.TaxRate,
            Quantity = product.AvailableStock,
            UnitType = product.UnitType,
            Stock = 185m
        });
        var cut = RenderWithProducts(product);

        _cartState.Setup(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)))
            .Returns(Task.FromResult(CartAddOutcome.OutOfStock));

        AddProduct(cut, product);

        cut.WaitForAssertion(() =>
            Assert.Contains("Producto sin stock", cut.Find("[data-testid='toast-host'] div[role='alert']").TextContent));
        _cartState.Verify(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)), Times.Once);
        _cartState.Verify(c => c.RefreshStockSnapshot(It.IsAny<StorefrontProductDto>()), Times.Never);
    }
}
