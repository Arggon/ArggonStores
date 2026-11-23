using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components.Storefront;




























public sealed class StorefrontCatalogDataPlane : IDisposable
{
    private readonly IMarketplaceClientService _storeService;
    private readonly IStorefrontService _storefrontService;
    private readonly NavigationManager _navigationManager;
    private readonly ILogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly Func<string> _subdomain;
    private readonly Action _stateChanged;
    private readonly Func<Func<Task>, Task> _invokeAsync;
    private readonly Func<PublicStoreDto, Task> _storeLoaded;

    public StorefrontCatalogDataPlane(
        IMarketplaceClientService storeService,
        IStorefrontService storefrontService,
        NavigationManager navigationManager,
        ILogger logger,
        TimeProvider timeProvider,
        Func<string> subdomain,
        Action stateChanged,
        Func<Func<Task>, Task> invokeAsync,
        Func<PublicStoreDto, Task> storeLoaded)
    {
        _storeService = storeService;
        _storefrontService = storefrontService;
        _navigationManager = navigationManager;
        _logger = logger;
        _timeProvider = timeProvider;
        _subdomain = subdomain;
        _stateChanged = stateChanged;
        _invokeAsync = invokeAsync;
        _storeLoaded = storeLoaded;
        _navigationManager.LocationChanged += HandleLocationChanged;
        searchDebounce = SearchDebounceScheduler.LinkedTo(disposeCts, () => _invokeAsync(LoadProducts));
    }










    private int storeRequestId;

    public PublicStoreDto? Store { get; private set; }

    public List<StorefrontProductDto> Products { get; private set; } = new();
    public bool IsLoadingProducts { get; private set; } = true;

    public string? ProductsLoadError { get; private set; }











    public bool ProductsLoadFailed { get; private set; }











    public bool StoreNotFound { get; private set; }

    public List<StorefrontCategoryDto> Categories { get; private set; } = new();

    public string SearchTerm { get; private set; } = "";
    public Guid? SelectedCategoryId { get; private set; }
    public int CurrentPage { get; private set; } = 1;
    public int TotalPages { get; private set; } = 1;



    public string ProductListAnnouncement { get; private set; } = string.Empty;






    internal Task? SearchDebounceTaskForTests => searchDebounce.PendingLoad;






    public void SeedPageFromUrl() => CurrentPage = ReadPageFromUri();






    public async Task LoadReferenceData()
    {
        try
        {
            await Task.WhenAll(LoadCategories(), LoadStore());
        }
        catch (OperationCanceledException)
        {

        }
    }



    private async Task LoadStore()
    {
        var requestId = ++storeRequestId;
        try
        {
            var storeResult = await _storeService.GetPublicStoreAsync(_subdomain(), disposeCts.Token);
            if (requestId != storeRequestId)
            {
                return;
            }
            if (storeResult.Data != null)
            {
                Store = storeResult.Data;






                await _storeLoaded(Store);
            }
        }
        catch (OperationCanceledException)
        {

        }
        catch (Exception ex)
        {



            _logger.LogError(ex, "Error loading store for storefront {Subdomain}", _subdomain());
        }
    }








    private int categoriesRequestId;

    private async Task LoadCategories()
    {
        var requestId = ++categoriesRequestId;
        try
        {
            var categoriesResult = await _storefrontService.GetStorefrontCategoriesAsync(_subdomain());
            if (requestId != categoriesRequestId)
            {
                return;
            }





            if (categoriesResult.IsError && categoriesResult.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
            {
                StoreNotFound = true;
            }
            if (categoriesResult.Data != null)
            {
                Categories = categoriesResult.Data;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error loading categories for storefront {Subdomain}", _subdomain());
        }
    }





    private int productsRequestId;
    private CancellationTokenSource? productsCts;




    private readonly CancellationTokenSource disposeCts = new();






    private readonly SearchDebounceScheduler searchDebounce;

    public async Task LoadProducts()
    {

        productsCts?.Cancel();
        productsCts?.Dispose();
        productsCts = CancellationTokenSource.CreateLinkedTokenSource(disposeCts.Token);
        var requestId = ++productsRequestId;

        try
        {
            IsLoadingProducts = true;
            ProductsLoadError = null;
            ProductsLoadFailed = false;
            var productResponse = await _storefrontService.GetStorefrontProductsAsync(_subdomain(), SearchTerm, CurrentPage, pageSize, SelectedCategoryId, productsCts.Token);
            if (requestId != productsRequestId)
            {


                return;
            }





            if (productResponse.IsError && productResponse.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
            {
                StoreNotFound = true;
            }



            ProductsLoadFailed = productResponse.IsError;
            if (productResponse.Data != null)
            {




                if (CurrentPage > productResponse.Data.TotalPages && productResponse.Data.TotalPages >= 1)
                {
                    CurrentPage = productResponse.Data.TotalPages;
                    SyncPageToUrl();
                    await LoadProducts();
                    return;
                }

                Products = productResponse.Data.Items.ToList();
                TotalPages = productResponse.Data.TotalPages;
            }





            ProductListAnnouncement = ArggonStores.Web.Helpers.ProductListAnnouncement.BuildProductListAnnouncement(
                Products.Count, SearchTerm, SelectedCategoryId, Categories);
        }
        catch (OperationCanceledException)
        {

            return;
        }
        catch (Exception ex)
        {

            _logger.LogError(ex, "Error loading products for storefront {Subdomain}", _subdomain());
            ProductsLoadError = "No se pudieron cargar los productos. Intentá de nuevo más tarde.";
        }
        finally
        {
            if (requestId == productsRequestId)
            {
                IsLoadingProducts = false;




                try
                {
                    _stateChanged();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }
    }

    private const int pageSize = 24;













    public void ResetForFreshVisit()
    {
        searchDebounce.CancelPendingLoad();

        Store = null;
        Products = new();
        Categories = new();
        IsLoadingProducts = true;
        StoreNotFound = false;
        ProductsLoadError = null;
        ProductsLoadFailed = false;
        ProductListAnnouncement = string.Empty;
        SearchTerm = "";
        SelectedCategoryId = null;
        CurrentPage = ReadPageFromUri();
        TotalPages = 1;
    }











    public async Task ReloadCatalogForSubdomain(string targetSubdomain)
    {
        await LoadReferenceData();

        if (targetSubdomain != _subdomain())
        {
            return;
        }

        await LoadProducts();
    }



    public Task SelectCategory(Guid categoryId)
    {
        SelectedCategoryId = categoryId;
        CurrentPage = 1;
        SyncPageToUrl();
        return LoadProducts();
    }

    public Task ClearCategoryFilter()
    {
        SelectedCategoryId = null;
        CurrentPage = 1;
        SyncPageToUrl();
        return LoadProducts();
    }



    public void HandleSearchInput(ChangeEventArgs e)
    {
        SearchTerm = e.Value?.ToString() ?? "";
        CurrentPage = 1;



        SyncPageToUrl();
        searchDebounce.Schedule(_timeProvider);
    }








    public Task ClearSearch()
    {
        searchDebounce.CancelPendingLoad();
        SearchTerm = "";
        SelectedCategoryId = null;
        CurrentPage = 1;
        SyncPageToUrl();
        return LoadProducts();
    }








    private void HandleLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        var page = ReadPageFromUri();
        if (page == CurrentPage)
        {
            return;
        }

        CurrentPage = page;
        _ = _invokeAsync(LoadProducts);
    }

    private int ReadPageFromUri()
    {
        var query = new Uri(_navigationManager.Uri).Query;
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0 || pair[..separator] != "page")
            {
                continue;
            }


            return int.TryParse(pair[(separator + 1)..], out var page) && page >= 1 ? page : 1;
        }

        return 1;
    }

    private void SyncPageToUrl(bool replace = true)
    {
        var uri = new Uri(_navigationManager.Uri);
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        if (CurrentPage <= 1)
        {
            query.Remove("page");
        }
        else
        {
            query["page"] = CurrentPage.ToString();
        }

        var newQuery = query.ToString();
        var target = uri.GetLeftPart(UriPartial.Path)
            + (string.IsNullOrEmpty(newQuery) ? string.Empty : "?" + newQuery)
            + uri.Fragment;



        _navigationManager.NavigateTo(target, forceLoad: false, replace: replace);
    }




    public async Task ChangePage(int page)
    {


        var clamped = Math.Clamp(page, 1, Math.Max(1, TotalPages));
        if (clamped == CurrentPage)
        {
            return;
        }

        CurrentPage = clamped;
        SyncPageToUrl(replace: false);
        await LoadProducts();
    }

    public void Dispose()
    {
        _navigationManager.LocationChanged -= HandleLocationChanged;


        searchDebounce.Dispose();
        disposeCts.Cancel();
        disposeCts.Dispose();
        productsCts?.Dispose();
    }
}
