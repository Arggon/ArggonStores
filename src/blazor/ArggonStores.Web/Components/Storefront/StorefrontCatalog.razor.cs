using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.JSInterop;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;
using ArggonStores.Shared.Cart;
using ArggonStores.Web.Helpers;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components.Storefront;























public partial class StorefrontCatalog : IDisposable
{
    [Inject]
    private ILogger<StorefrontCatalog> Logger { get; set; } = default!;

    [Inject]
    private IMarketplaceClientService StoreService { get; set; } = default!;

    [Inject]
    private IStorefrontService StorefrontService { get; set; } = default!;

    [Inject]
    private IStorefrontCartState CartState { get; set; } = default!;

    [Inject]
    private ICustomerSessionState CustomerSession { get; set; } = default!;

    [Inject]
    private IConfiguration Configuration { get; set; } = default!;

    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;



    [Inject]
    private IToastService ToastService { get; set; } = default!;




    [Inject]
    private TimeProvider TimeProvider { get; set; } = default!;

    [Parameter]
    public string Subdomain { get; set; } = string.Empty;





    [Parameter]
    public bool CatalogActive { get; set; } = true;





    [Parameter]
    public EventCallback<PublicStoreDto> OnStoreLoaded { get; set; }



    [Parameter]
    public EventCallback<StorefrontCheckoutOrderCreated> OnOrderCreated { get; set; }








    internal StorefrontCatalogDataPlane DataPlane { get; private set; } = null!;



    private string? CurrencySymbol => DataPlane.Store?.CurrencySymbol;





    private string? accountsBaseUrl;





    private bool showCheckoutForm = false;









    private string loadedSubdomain = string.Empty;



    internal Task? SearchDebounceTaskForTests => DataPlane.SearchDebounceTaskForTests;

    protected override void OnInitialized()
    {
        DataPlane = new StorefrontCatalogDataPlane(
            StoreService,
            StorefrontService,
            NavigationManager,
            Logger,
            TimeProvider,
            () => Subdomain,
            StateHasChanged,
            InvokeAsync,
            store => OnStoreLoaded.InvokeAsync(store));
        CustomerSession.OnChange += OnCustomerSessionChanged;
    }

    protected override async Task OnInitializedAsync()
    {






        loadedSubdomain = Subdomain;




        DataPlane.SeedPageFromUrl();

        CartState.SetSubdomain(Subdomain);











        try
        {
            await Task.WhenAll(CartState.InitializeAsync(), DataPlane.LoadReferenceData());
        }
        catch (OperationCanceledException)
        {

        }





        await DataPlane.LoadProducts();

        accountsBaseUrl = Configuration.GetValue<string?>("Accounts:BaseUrl");
        await CustomerSession.InitializeAsync();
        ApplyAuthenticatedSession();





        await OrderTokenStorage.SweepStaleOrderTokensAsync(JSRuntime, Logger);
    }
















    private async Task ReloadForSubdomainAsync()
    {
        var targetSubdomain = Subdomain;



        weightModalProduct = null;
        showCheckoutForm = false;
        DataPlane.ResetForFreshVisit();




        CartState.SetSubdomain(targetSubdomain);
        await CartState.InitializeAsync();
        if (targetSubdomain != Subdomain)
        {
            return;
        }

        await DataPlane.ReloadCatalogForSubdomain(targetSubdomain);

        if (targetSubdomain == Subdomain)
        {
            loadedSubdomain = targetSubdomain;
        }
    }





    private void ApplyAuthenticatedSession()
    {
        if (!CustomerSession.IsAuthenticated || CustomerSession.Customer is null)
            return;



        CartState.SetCustomerToken(CustomerSession.AccessToken);



    }




    private void OnCustomerSessionChanged()
    {
        ApplyAuthenticatedSession();
        if (CustomerSession.IsAuthenticated)
        {
            _ = SyncCartForCustomerAsync();
        }
        _ = InvokeAsync(StateHasChanged);
    }

    private async Task SyncCartForCustomerAsync()
    {
        try
        {
            await CartState.SyncCartWithServer();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Post-login cart sync failed for storefront {Subdomain}", Subdomain);
        }
    }



    private StorefrontProductDto? weightModalProduct;









    private const string OutOfStockMessage = "Producto sin stock";
    private const string AddedMessage = "Producto agregado al carrito";

    private void HandleAddClick(StorefrontProductDto product)
    {
        if (product.UnitType == Shared.Cart.CartItem.UnitTypeWeight)
        {











            if (GetWeightMax(product) <= 0)
            {
                _ = CartState.RefreshStockSnapshot(product);
            }

            weightModalProduct = product;
        }
        else
        {
            _ = HandleUnitAddAsync(product);
        }
    }














    private async Task HandleUnitAddAsync(StorefrontProductDto product)
    {
        var predicted = PredictAddOutcome(product, CartItem.QuantityGridFor(product.UnitType));
        ShowAddOutcomeToast(predicted);

        var outcome = await CartState.AddItem(product);
        if (outcome != predicted)
        {



            ShowAddOutcomeToast(outcome);
        }
    }







    private CartAddOutcome PredictAddOutcome(StorefrontProductDto product, decimal quantity)
    {
        var sellable = Math.Max(0m, product.AvailableStock
            - CartQuantityMath.SumQuantityFor(CartState.Items, product.Id, product.UnitType));

        return !product.InStock || quantity <= 0 || quantity > sellable
            ? CartAddOutcome.OutOfStock
            : CartAddOutcome.Added;
    }





    private void ShowAddOutcomeToast(CartAddOutcome outcome)
    {
        if (outcome == CartAddOutcome.OutOfStock)
        {
            ToastService.Show(OutOfStockMessage, ToastType.Error);
        }
        else
        {
            ToastService.Show(AddedMessage, ToastType.Success);
        }
    }

    private void CloseWeightModal()
    {
        weightModalProduct = null;
    }



    private decimal GetWeightMax(StorefrontProductDto product)
    {
        var inCart = CartQuantityMath.SumQuantityFor(
            CartState.Items, product.Id, Shared.Cart.CartItem.UnitTypeWeight);

        return Math.Max(0, product.AvailableStock - inCart);
    }

    private async Task HandleWeightConfirmed(decimal weight)
    {
        var product = weightModalProduct;
        if (product is null || weight <= 0)
        {
            CloseWeightModal();
            return;
        }









        var outcome = await CartState.AddItem(product, weight);
        ShowAddOutcomeToast(outcome);
        if (outcome == CartAddOutcome.OutOfStock)
        {
            return;
        }

        CloseWeightModal();
    }




    private string? GetCartLineCategory(Shared.Cart.CartItem item) =>
        DataPlane.Products.FirstOrDefault(p => p.Id == item.ProductId)?.CategoryName;



    private void HandleCheckout()
    {
        showCheckoutForm = true;
    }



    private const string activeChipClass = "rounded-full border border-primary bg-primary px-5 py-2.5 text-[0.9375rem] font-medium text-on-primary shadow-sm transition-all duration-300 hover:-translate-y-0.5 hover:shadow-md";
    private const string idleChipClass = "rounded-full border border-outline-variant bg-surface-container-lowest px-5 py-2.5 text-[0.9375rem] font-medium text-on-surface-variant shadow-sm transition-all duration-300 hover:-translate-y-0.5 hover:shadow-md hover:bg-surface-container-low";





    private const int MaxShownSearchTermLength = 60;



    private bool HasActiveCatalogFilter =>
        !string.IsNullOrWhiteSpace(DataPlane.SearchTerm) || DataPlane.SelectedCategoryId is not null;




    private string ZeroResultTitle =>
        HasActiveCatalogFilter ? "No se encontraron productos" : "No hay productos disponibles";

    private string ZeroResultDescription
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(DataPlane.SearchTerm))
            {
                var term = DataPlane.SearchTerm.Trim();
                if (term.Length > MaxShownSearchTermLength)
                {
                    term = term[..MaxShownSearchTermLength] + "…";
                }

                return $"No hay resultados para '{term}'. Probá con otro término de búsqueda.";
            }

            return DataPlane.SelectedCategoryId is not null
                ? "Esta categoría no tiene productos. Explorá el catálogo completo."
                : "Esta tienda aún no tiene productos publicados.";
        }
    }




    private string ClearSearchLabel =>
        string.IsNullOrWhiteSpace(DataPlane.SearchTerm) ? "Ver todos los productos" : "Limpiar búsqueda";

    private void HandleCheckoutCancelled()
    {
        showCheckoutForm = false;
    }





    private Task ForwardOrderCreated(StorefrontCheckoutOrderCreated created) =>
        OnOrderCreated.InvokeAsync(created);

    protected override async Task OnParametersSetAsync()
    {






        if (Subdomain != loadedSubdomain)
        {
            await ReloadForSubdomainAsync();
        }
    }

    public void Dispose()
    {



        DataPlane?.Dispose();
        CustomerSession.OnChange -= OnCustomerSessionChanged;
    }
}
