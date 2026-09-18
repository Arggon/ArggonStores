using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Pages;

public partial class Inventory
{
    [Inject]
    private ILogger<Inventory> Logger { get; set; } = default!;

    [Inject]
    private IStoreInventoryClientService StoreService { get; set; } = default!;

    [Inject]
    private IAuthState AuthState { get; set; } = default!;

    [Inject]
    private IProductService ProductService { get; set; } = default!;

    [Inject]
    private ICategoryService CategoryService { get; set; } = default!;

    [Inject]
    private IBarcodeScanService BarcodeScanService { get; set; } = default!;

    // Nullable inject (same convention as Storefront.razor.cs): production DI
    // registers TimeProvider.System (Program.cs) and tests may substitute a
    // FakeTimeProvider; when unset it falls back to the system clock.
    [Inject]
    private TimeProvider? TimeProvider { get; set; }

    [SupplyParameterFromQuery(Name = "productId")]
    private Guid? TargetProductId { get; set; }

    private string search = "";
    private List<ProductDto> products = new();
    private List<CategoryListDto> categories = new();
    private string? selectedCategoryId;

    private int currentPage = 1;
    private int pageSize = 20;
    private int totalPages = 1;
    private int totalCount = 0;

    // Load flag + response-staleness guard (task-issue-4): PagerNav's
    // disabled-by-busy state is only a visual/a11y affordance — the host owns
    // request gating under load. Each LoadProducts cancels the previous
    // in-flight load, and a superseded response is discarded instead of
    // clobbering the grid (same pattern as Storefront.razor.cs).
    private bool isBusy;
    private CancellationTokenSource? productsCts;
    private int productsRequestId;

    // Search debounce (task-replace-remaining-systemtimerstimer-debounces, replacing
    // the System.Timers.Timer, same pattern as Storefront.razor.cs): each keystroke
    // cancels the previous pending delay and starts a new one, so the load fires
    // only after the full 500 ms quiet period. The delay runs through the injected
    // TimeProvider (Task.Delay(TimeSpan, TimeProvider, CancellationToken)) so tests
    // drive it deterministically with a FakeTimeProvider. Each pending delay is
    // linked to disposeCts, so disposal mid-debounce cancels it and no fetch can
    // happen afterwards.
    private static readonly TimeSpan SearchDebounce = TimeSpan.FromMilliseconds(500);
    private CancellationTokenSource? searchDebounceCts;
    private Task? searchDebounceTask;
    private readonly CancellationTokenSource disposeCts = new();

    // Test seam (task-port-deterministic-debounce-seam-to-inventorypagetest, mirroring
    // Storefront's SearchDebounceTaskForTests): awaiting this task deterministically
    // drives the asynchronous Task.Delay continuation and the subsequent
    // InvokeAsync(LoadProducts) to quiescence — no wall-clock polling, which raced
    // the thread pool under full-suite parallel load. Same convention as the other
    // InternalsVisibleTo test exposures in Services/.
    internal Task? SearchDebounceTaskForTests => searchDebounceTask;

    private void ScheduleDebouncedSearchLoad()
    {
        searchDebounceCts?.Cancel();
        searchDebounceCts?.Dispose();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(disposeCts.Token);
        searchDebounceCts = cts;
        searchDebounceTask = RunDebouncedSearchLoadAsync(cts);
    }

    private async Task RunDebouncedSearchLoadAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(SearchDebounce, TimeProvider ?? TimeProvider.System, cts.Token);
            await InvokeAsync(LoadProducts);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer keystroke or by disposal — expected, no fetch.
        }
    }

    // Product Modal state
    private bool showProductModal = false;
    private bool isEditingProduct = false;
    private Guid? editingProductId;
    private ProductDto? editingProductForModal;

    // Delete confirm
    private bool showDeleteConfirm = false;

    // Category Modal state
    private bool showCategoryModal = false;

    // Toast state
    private string? toastMessage;
    private bool toastIsError;

    // Product Picker state
    private bool showProductPicker = false;

    // Stock Modal state
    private bool showStockModal = false;
    private ProductDto? editingStockProduct;

    // Price Modal state
    private bool showPriceModal = false;
    private ProductDto? editingPriceProduct;

    protected override async Task OnInitializedAsync()
    {
        BarcodeScanService.BarcodeScanned += OnBarcodeScanned;
        await LoadCategories();
        await LoadProducts();
        await AutoSelectRestockTarget();
    }

    private async Task AutoSelectRestockTarget()
    {
        if (TargetProductId == null) return;

        var target = products.FirstOrDefault(p => p.Id == TargetProductId.Value);
        if (target != null)
        {
            OpenStockModal(target);
            return;
        }

        try
        {
            var result = await ProductService.GetProductAsync(TargetProductId.Value);
            var product = result.Data;
            if (product == null) return;

            search = string.IsNullOrEmpty(product.Barcode) ? product.Name : product.Barcode;
            currentPage = 1;
            await LoadProducts();

            var located = products.FirstOrDefault(p => p.Id == TargetProductId.Value);
            if (located != null)
            {
                OpenStockModal(located);
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error locating target product {ProductId} in inventory", TargetProductId.Value);
        }
    }

    private async void OnBarcodeScanned(object? sender, string barcode)
    {
        currentPage = 1;
        search = barcode;
        await LoadProducts();
    }

    private async Task LoadProducts()
    {
        // Cancel any in-flight load and start a fresh linked CTS for this request.
        productsCts?.Cancel();
        productsCts?.Dispose();
        productsCts = CancellationTokenSource.CreateLinkedTokenSource(disposeCts.Token);
        var requestId = ++productsRequestId;

        try
        {
            if (string.IsNullOrEmpty(AuthState.StoreId))
            {
                return;
            }

            isBusy = true;
            var response = await ProductService.GetProductsAsync(currentPage, pageSize, search, selectedCategoryId, productsCts.Token);
            if (requestId != productsRequestId)
            {
                // A newer load superseded this one (rapid page/search/category
                // change); discard the stale response instead of clobbering the UI.
                return;
            }

            var data = response.Data;
            if (data != null)
            {
                products = data.Items.ToList();
                totalCount = data.TotalCount;
                totalPages = data.TotalPages;
            }

            try
            {
                var inventoryResult = await StoreService.GetStoreInventoryAsync(Guid.Parse(AuthState.StoreId!), productsCts.Token);
                if (requestId != productsRequestId)
                {
                    return;
                }

                if (inventoryResult.Data != null)
                {
                    var inventory = inventoryResult.Data;
                    for (var i = 0; i < products.Count; i++)
                    {
                        var product = products[i];
                        var inv = inventory.FirstOrDefault(inv => inv.ProductId == product.Id);
                        if (inv != null)
                        {
                            products[i] = product with { Stock = inv.Stock, MinStock = inv.MinStock };
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Superseded or disposed mid-merge: handled by the guard/finally.
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Error merging store inventory for store {StoreId}", AuthState.StoreId);
            }
        }
        catch (OperationCanceledException)
        {
            // Cancelled by a newer load or by disposal: not an error, leave the UI as-is.
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error loading products");
            ShowToast("Error al cargar productos", true);
        }
        finally
        {
            if (requestId == productsRequestId)
            {
                isBusy = false;
                // Refresh the grid even when a guard above returned early; the
                // pager's busy affordance must clear with the request's outcome.
                // Disposal can race the in-flight load: re-rendering a disposed
                // component throws, so guard it (same as Storefront.razor.cs).
                try
                {
                    StateHasChanged();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }
    }

    private async Task LoadCategories()
    {
        try
        {
            categories = (await CategoryService.GetCategoriesAsync()).Data ?? new();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error loading product categories");
        }
    }

    private void HandleSearchInput()
    {
        currentPage = 1;
        ScheduleDebouncedSearchLoad();
    }

    private async Task OnCategoryChanged()
    {
        currentPage = 1;
        await LoadProducts();
    }

    // PagerNav callback: the pager re-checks the page bounds itself; the busy
    // guard here owns request gating under load (see LoadProducts).
    private async Task ChangePage(int page)
    {
        if (isBusy || page == currentPage)
        {
            return;
        }

        if (page >= 1 && page <= totalPages)
        {
            currentPage = page;
            await LoadProducts();
        }
    }

    // --- Product Modal ---
    private void OpenCreateProductModal()
    {
        isEditingProduct = false;
        editingProductId = null;
        editingProductForModal = null;
        showProductModal = true;
    }

    private void OpenEditProductModal(ProductDto product)
    {
        isEditingProduct = true;
        editingProductId = product.Id;
        editingProductForModal = product;
        showProductModal = true;
    }

    private void CloseProductModal()
    {
        showProductModal = false;
        editingProductForModal = null;
    }

    private async Task HandleProductSaved()
    {
        CloseProductModal();
        await LoadProducts();
        ShowToast(isEditingProduct ? "Producto actualizado" : "Producto creado");
    }

    // --- Product Picker ---
    private void OpenProductPicker()
    {
        showProductPicker = true;
    }

    private void CloseProductPicker()
    {
        showProductPicker = false;
    }

    private void OpenCreateProductModalFromPicker()
    {
        OpenCreateProductModal();
    }

    private async Task HandleProductsAdded()
    {
        await LoadProducts();
        ShowToast("Productos agregados al inventario");
    }

    // --- Stock Modal ---
    private void OpenStockModal(ProductDto product)
    {
        editingStockProduct = product;
        showStockModal = true;
    }

    private void CloseStockModal()
    {
        showStockModal = false;
        editingStockProduct = null;
    }

    private void HandleStockSaved(decimal newStock)
    {
        if (editingStockProduct != null)
        {
            var idx = products.FindIndex(p => p.Id == editingStockProduct.Id);
            if (idx >= 0)
                products[idx] = editingStockProduct with { Stock = newStock };
            else
                editingStockProduct = editingStockProduct with { Stock = newStock };
        }
        ShowToast("Stock actualizado");
    }

    // --- Price Modal ---
    private void OpenPriceModal(ProductDto product)
    {
        editingPriceProduct = product;
        showPriceModal = true;
    }

    private void ClosePriceModal()
    {
        showPriceModal = false;
        editingPriceProduct = null;
    }

    private void HandlePriceSaved(decimal newPrice)
    {
        if (editingPriceProduct != null)
        {
            var idx = products.FindIndex(p => p.Id == editingPriceProduct.Id);
            if (idx >= 0)
                products[idx] = editingPriceProduct with { Price = newPrice };
            else
                editingPriceProduct = editingPriceProduct with { Price = newPrice };
        }
        ShowToast("Precio actualizado");
    }

    // --- Category Modal ---
    private void OpenCategoryManager()
    {
        showCategoryModal = true;
    }

    private void CloseCategoryModal()
    {
        showCategoryModal = false;
    }

    private async Task HandleCategorySuccess()
    {
        await LoadCategories();
        ShowToast("Categoría actualizada");
    }

    // --- Delete ---
    private void OpenDeleteConfirm()
    {
        showDeleteConfirm = true;
    }

    private void CancelDeleteConfirm()
    {
        showDeleteConfirm = false;
    }

    private async Task ConfirmDeleteProduct()
    {
        if (editingProductId == null) return;

        try
        {
            await ProductService.DeleteProductAsync(editingProductId.Value);
            await LoadProducts();
            ShowToast("Producto eliminado");
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error deleting product {ProductId}", editingProductId.Value);
            ShowToast("Error al eliminar producto", true);
        }

        showDeleteConfirm = false;
        CloseProductModal();
    }

    // --- Description Modal ---
    // (handled inside ProductFormModal via InventoryDescriptionModal)

    // --- Toast ---
    private void ShowToast(string message, bool isError = false)
    {
        toastMessage = message;
        toastIsError = isError;
        StateHasChanged();

        Task.Delay(3000).ContinueWith(_ =>
        {
            toastMessage = null;
            InvokeAsync(StateHasChanged);
        });
    }

    private void ClearToast()
    {
        toastMessage = null;
    }

    public void Dispose()
    {
        // Cancel any pending debounced search load before tearing down disposeCts —
        // the linked delay must observe cancellation, never a disposed source.
        searchDebounceCts?.Cancel();
        searchDebounceCts?.Dispose();
        // Same hygiene for an in-flight product load linked to disposeCts.
        productsCts?.Cancel();
        productsCts?.Dispose();
        disposeCts.Cancel();
        disposeCts.Dispose();
        BarcodeScanService.BarcodeScanned -= OnBarcodeScanned;
    }
}
