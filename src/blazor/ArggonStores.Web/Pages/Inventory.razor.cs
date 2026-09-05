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

    private System.Timers.Timer? searchTimer;

    // Product Modal state
    private bool showProductModal = false;
    private bool isEditingProduct = false;
    private Guid? editingProductId;
    private ProductDto? editingProductForModal;

    // Delete confirm
    private bool showDeleteConfirm = false;

    // Description Modal state
    private bool showDescriptionModal = false;
    private string descriptionDraft = "";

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
        searchTimer = new System.Timers.Timer(500);
        searchTimer.Elapsed += async (sender, e) => await InvokeAsync(LoadProducts);
        searchTimer.AutoReset = false;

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
        try
        {
            if (!string.IsNullOrEmpty(AuthState.StoreId))
            {
                var response = await ProductService.GetProductsAsync(currentPage, pageSize, search, selectedCategoryId);
                var data = response.Data;
                if (data != null)
                {
                    products = data.Items.ToList();
                    totalCount = data.TotalCount;
                    totalPages = data.TotalPages;
                }

                try
                {
                    var inventoryResult = await StoreService.GetStoreInventoryAsync(Guid.Parse(AuthState.StoreId!));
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
                catch (Exception ex)
                {
                    Logger.LogWarning(ex, "Error merging store inventory for store {StoreId}", AuthState.StoreId);
                }

                StateHasChanged();
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error loading products");
            ShowToast("Error al cargar productos", true);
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
        searchTimer?.Stop();
        searchTimer?.Start();
    }

    private void HandleSearch(KeyboardEventArgs e)
    {
        currentPage = 1;
        searchTimer?.Stop();
        searchTimer?.Start();
    }

    private async Task OnCategoryChanged()
    {
        currentPage = 1;
        await LoadProducts();
    }

    private async Task ChangePage(int page)
    {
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
    private void OpenDescriptionModal()
    {
        descriptionDraft = editingProductForModal?.Description ?? "";
        showDescriptionModal = true;
    }

    private void CloseDescriptionModal()
    {
        showDescriptionModal = false;
    }

    private void SaveDescription(string value)
    {
        if (editingProductForModal != null)
        {
            editingProductForModal = editingProductForModal with { Description = string.IsNullOrWhiteSpace(value) ? null : value };
        }
        showDescriptionModal = false;
    }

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
        searchTimer?.Stop();
        searchTimer?.Dispose();
        BarcodeScanService.BarcodeScanned -= OnBarcodeScanned;
    }
}
