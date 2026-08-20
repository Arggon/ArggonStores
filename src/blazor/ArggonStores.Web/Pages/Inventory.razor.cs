using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Inventory;

namespace ArggonStores.Web.Pages;

// Partial class generated from Inventory.razor
public partial class Inventory
{
    [Inject]
    private IStoreService StoreService { get; set; } = default!;

    [Inject]
    private IAuthState AuthState { get; set; } = default!;

    [Inject]
    private IProductService ProductService { get; set; } = default!;

    [Inject]
    private ICategoryService CategoryService { get; set; } = default!;

    [Inject]
    private IBarcodeScanService BarcodeScanService { get; set; } = default!;

    private string search = "";
    private List<ProductDto> products = new();
    private List<CategoryListDto> categories = new();
    private string? selectedCategoryId;

    private int currentPage = 1;
    private int pageSize = 20;
    private int totalPages = 1;
    private int totalCount = 0;

    private System.Timers.Timer? searchTimer;

    // Inline editing state
    private Guid? editingStockId;
    private decimal editStockValue;
    private Guid? editingPriceId;
    private decimal editPriceValue;

    // Product Modal state
    private bool showProductModal = false;
    private bool isEditingProduct = false;
    private Guid? editingProductId;
    private ProductFormData productForm = new();

    // Category Modal state
    private bool showCategoryModal = false;
    private string newCategoryName = "";
    private Guid? editingCategoryId;
    private string editCategoryName = "";

    // Toast state
    private string? toastMessage;
    private bool toastIsError;

    // Product Picker state
    private bool showProductPicker = false;

    // Stock Modal state
    private bool showStockModal = false;
    private ProductDto? editingStockProduct;
    private decimal modalStockValue;
    private bool isSavingStock = false;

    // Price Modal state
    private bool showPriceModal = false;
    private ProductDto? editingPriceProduct;
    private decimal modalPriceValue;
    private bool isSavingPrice = false;

    protected override async Task OnInitializedAsync()
    {
        searchTimer = new System.Timers.Timer(500);
        searchTimer.Elapsed += async (sender, e) => await InvokeAsync(LoadProducts);
        searchTimer.AutoReset = false;

        BarcodeScanService.BarcodeScanned += OnBarcodeScanned;
        await LoadCategories();
        await LoadProducts();
    }

    private async void OnBarcodeScanned(object? sender, string barcode)
    {
        // Jump to the first page and search by barcode.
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

                // Load inventory data and merge with products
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
                catch
                {
                    // Ignore inventory load errors
                }

                StateHasChanged();
            }
        }
        catch (Exception)
        {
            ShowToast("Error al cargar productos", true);
        }
    }

    private async Task LoadCategories()
    {
        try
        {
            categories = (await CategoryService.GetCategoriesAsync()).Data ?? new();
        }
        catch
        {
            // Ignore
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

    // --- Inline Stock Editing ---
    private void StartEditStock(ProductDto product)
    {
        editingStockId = product.Id;
        editStockValue = product.Stock;
    }

    private async Task SaveStock(ProductDto product)
    {
        if (editingStockId == product.Id)
        {
            try
            {
                var normalizedStock = NormalizeStock(editStockValue, product.UnitType);
                if (normalizedStock != product.Stock)
                {
                    var existingMinStock = product.MinStock;
                    var idx = products.IndexOf(product);
                    await StoreService.UpdateInventoryAsync(Guid.Parse(AuthState.StoreId!), product.Id, new UpdateInventoryDto { Stock = normalizedStock, MinStock = existingMinStock });
                    if (idx >= 0) products[idx] = product with { Stock = normalizedStock };
                    ShowToast("Stock actualizado");
                }
            }
            catch
            {
                ShowToast("Error al actualizar stock", true);
            }
            finally
            {
                editingStockId = null;
            }
        }
    }

    private async Task HandleStockKey(KeyboardEventArgs e, ProductDto product)
    {
        if (e.Key == "Enter")
        {
            await SaveStock(product);
        }
        else if (e.Key == "Escape")
        {
            editingStockId = null;
        }
    }

    private static decimal NormalizeStock(decimal value, string unitType)
        => unitType == "Weight" ? Math.Round(value, 1, MidpointRounding.AwayFromZero) : Math.Round(value, 0, MidpointRounding.AwayFromZero);

    // --- Inline Price Editing ---
    private void StartEditPrice(ProductDto product)
    {
        editingPriceId = product.Id;
        editPriceValue = product.Price;
    }

    private async Task SavePrice(ProductDto product)
    {
        if (editingPriceId == product.Id)
        {
            try
            {
                var currentPrice = product.Price;
                if (editPriceValue != currentPrice)
                {
                    var idx = products.IndexOf(product);
                    await StoreService.UpdateStoreProductPriceAsync(Guid.Parse(AuthState.StoreId!), product.Id, new UpdateStoreProductPriceRequest { Price = editPriceValue });
                    if (idx >= 0) products[idx] = product with { Price = editPriceValue };
                    ShowToast("Precio actualizado");
                }
            }
            catch
            {
                ShowToast("Error al actualizar precio", true);
            }
            finally
            {
                editingPriceId = null;
            }
        }
    }

    private async Task HandlePriceKey(KeyboardEventArgs e, ProductDto product)
    {
        if (e.Key == "Enter")
        {
            await SavePrice(product);
        }
        else if (e.Key == "Escape")
        {
            editingPriceId = null;
        }
    }

    // --- Product Modal ---
    private void OpenCreateProductModal()
    {
        isEditingProduct = false;
        editingProductId = null;
        productForm = new ProductFormData { UnitType = "Unit" };
        showProductModal = true;
    }

    private void OpenEditProductModal(ProductDto product)
    {
        isEditingProduct = true;
        editingProductId = product.Id;
        productForm = new ProductFormData
        {
            Name = product.Name,
            Barcode = product.Barcode ?? string.Empty,
            Description = product.Description ?? string.Empty,
            Price = product.Price,
            TaxRate = product.TaxRate,
            UnitType = product.UnitType,
            CategoryId = product.CategoryId.ToString()
        };
        showProductModal = true;
    }

    private void CloseProductModal()
    {
        showProductModal = false;
    }

    private async Task SaveProduct()
    {
        try
        {
            if (isEditingProduct && editingProductId != null)
            {
                var updateReq = productForm.ToUpdateRequest();
                await ProductService.UpdateProductAsync(editingProductId.Value, updateReq);
                ShowToast("Producto actualizado");
            }
            else
            {
                var request = productForm.ToCreateRequest();
                var created = await ProductService.CreateProductAsync(request);
                await StoreService.AddStoreProductAsync(Guid.Parse(AuthState.StoreId!), created.Id);
                ShowToast("Producto creado");
            }

            CloseProductModal();
            await LoadProducts();
        }
        catch
        {
            ShowToast("Error al guardar producto", true);
        }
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
        modalStockValue = product.Stock;
        showStockModal = true;
    }

    private void CloseStockModal()
    {
        showStockModal = false;
        editingStockProduct = null;
    }

    private async Task SaveStockFromModal()
    {
        if (editingStockProduct == null) return;

        isSavingStock = true;
        try
        {
            if (modalStockValue != editingStockProduct.Stock)
            {
                var normalizedStock = NormalizeStock(modalStockValue, editingStockProduct.UnitType);
                await StoreService.UpdateInventoryAsync(Guid.Parse(AuthState.StoreId!), editingStockProduct.Id, new UpdateInventoryDto { Stock = normalizedStock, MinStock = editingStockProduct.MinStock });
                editingStockProduct = editingStockProduct with { Stock = normalizedStock };
                ShowToast("Stock actualizado");
            }
            CloseStockModal();
            StateHasChanged();
        }
        catch
        {
            ShowToast("Error al actualizar stock", true);
        }
        finally
        {
            isSavingStock = false;
        }
    }

    // --- Price Modal ---
    private void OpenPriceModal(ProductDto product)
    {
        editingPriceProduct = product;
        modalPriceValue = product.Price;
        showPriceModal = true;
    }

    private void ClosePriceModal()
    {
        showPriceModal = false;
        editingPriceProduct = null;
    }

    private async Task SavePriceFromModal()
    {
        if (editingPriceProduct == null) return;

        isSavingPrice = true;
        try
        {
            var currentPrice = editingPriceProduct.Price;
            if (modalPriceValue != currentPrice)
            {
                await StoreService.UpdateStoreProductPriceAsync(Guid.Parse(AuthState.StoreId!), editingPriceProduct.Id, new UpdateStoreProductPriceRequest { Price = modalPriceValue });
                editingPriceProduct = editingPriceProduct with { Price = modalPriceValue };
                ShowToast("Precio actualizado");
            }
            ClosePriceModal();
            StateHasChanged();
        }
        catch
        {
            ShowToast("Error al actualizar precio", true);
        }
        finally
        {
            isSavingPrice = false;
        }
    }

    // --- Category Modal ---
    private void OpenCategoryManager()
    {
        showCategoryModal = true;
    }

    private void CloseCategoryModal()
    {
        showCategoryModal = false;
        newCategoryName = "";
        editingCategoryId = null;
    }

    private async Task CreateCategory()
    {
        if (string.IsNullOrWhiteSpace(newCategoryName)) return;

        try
        {
            await CategoryService.CreateCategoryAsync(new CreateCategoryRequest { Name = newCategoryName });
            newCategoryName = "";
            await LoadCategories();
            ShowToast("Categoría creada");
        }
        catch
        {
            ShowToast("Error al crear categoría", true);
        }
    }

    private void StartEditCategory(CategoryListDto category)
    {
        editingCategoryId = category.Id;
        editCategoryName = category.Name;
    }

    private async Task SaveCategory(CategoryListDto category)
    {
        if (editingCategoryId == category.Id)
        {
            try
            {
                if (editCategoryName != category.Name && !string.IsNullOrWhiteSpace(editCategoryName))
                {
                    await CategoryService.UpdateCategoryAsync(category.Id, new UpdateCategoryRequest { Name = editCategoryName });
                    await LoadCategories();
                    ShowToast("Categoría actualizada");
                }
            }
            catch
            {
                ShowToast("Error al actualizar categoría", true);
            }
            finally
            {
                editingCategoryId = null;
            }
        }
    }

    private async Task HandleCategoryKey(KeyboardEventArgs e, CategoryListDto category)
    {
        if (e.Key == "Enter")
        {
            await SaveCategory(category);
        }
        else if (e.Key == "Escape")
        {
            editingCategoryId = null;
        }
    }

    private async Task DeleteCategory(Guid id)
    {
        try
        {
            await CategoryService.DeleteCategoryAsync(id);
            await LoadCategories();
            ShowToast("Categoría eliminada");
        }
        catch
        {
            ShowToast("Error al eliminar categoría", true);
        }
    }

    private async Task DeleteProduct(Guid id)
    {
        try
        {
            await ProductService.DeleteProductAsync(id);
            await LoadProducts();
            ShowToast("Producto eliminado");
        }
        catch
        {
            ShowToast("Error al eliminar producto", true);
        }
    }

    private class ProductFormData
    {
        public string Name { get; set; } = string.Empty;
        public string Barcode { get; set; } = string.Empty;
        public string? Description { get; set; }
        public decimal Price { get; set; }
        public decimal TaxRate { get; set; }
        public string UnitType { get; set; } = "Unit";
        public string CategoryId { get; set; } = string.Empty;

        public CreateProductRequest ToCreateRequest() => new()
        {
            Name = Name.Trim(),
            Barcode = Barcode,
            Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
            Price = Price,
            UnitType = UnitType,
            TaxRate = TaxRate,
            CategoryId = Guid.Parse(CategoryId)
        };

        public UpdateProductRequest ToUpdateRequest() => new()
        {
            Name = Name.Trim(),
            Barcode = Barcode,
            Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
            Price = Price,
            UnitType = UnitType,
            TaxRate = TaxRate,
            CategoryId = Guid.Parse(CategoryId)
        };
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

    private static string FormatMoney(decimal value) => $"${value:N2}";

    public void Dispose()
    {
        searchTimer?.Stop();
        searchTimer?.Dispose();
        BarcodeScanService.BarcodeScanned -= OnBarcodeScanned;
    }
}
