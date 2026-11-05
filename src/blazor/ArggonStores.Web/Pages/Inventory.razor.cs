using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Components.Inventory;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using static ArggonStores.Web.Formatting;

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
    private IStoreAccessState StoreAccess { get; set; } = default!;

    [Inject]
    private IBarcodeScanService BarcodeScanService { get; set; } = default!;

    // Nullable inject (same convention as Storefront.razor.cs): production DI
    // registers TimeProvider.System (Program.cs) and tests may substitute a
    // FakeTimeProvider; when unset it falls back to the system clock.
    [Inject]
    private TimeProvider? TimeProvider { get; set; }

    [SupplyParameterFromQuery(Name = "productId")]
    private Guid? TargetProductId { get; set; }

    // 973 S2b: a store whose capabilities deny catalog writes keeps the read
    // grid but loses every editor. UI only — the API StoreAccessGate remains the
    // source of truth (a deep-linked write still gets 403 store_access_denied).
    private bool CanMutateCatalog => StoreAccess.CanMutateCatalog;

    // 973 S2b follow-up: the invalid-rate chip stays a valid warning in read-only
    // mode, but its tooltip must not point at an editor the manager cannot open.
    private string TaxWarningTooltip(ProductDto product)
    {
        var rate = FormatTaxRatePercent(product.TaxRate);
        var fix = CanMutateCatalog
            ? "Editá el producto para corregirla."
            : "No se puede corregir mientras la tienda esté en solo lectura.";
        return $"Tasa de impuesto inválida: {rate}%. {fix}";
    }

    private bool CanMutateCatalogOrSkip()
    {
        if (StoreAccess.CanMutateCatalog)
        {
            return true;
        }

        Logger.LogDebug("Catalog mutate blocked for this store; ignoring the UI action (973 S2b).");
        return false;
    }

    // Product-grid data plane (products + store-inventory merge, search/debounce,
    // pagination, staleness guards). Component-owned by design — see the class
    // remarks on InventoryDataPlane. Built in OnInitialized, the first point where
    // the injected collaborators exist.
    internal InventoryDataPlane DataPlane { get; private set; } = null!;

    // Test seam (task-port-deterministic-debounce-seam-to-inventorypagetest):
    // forwarded from the data plane, where the debounce machinery lives since the
    // data-plane split.
    internal Task? SearchDebounceTaskForTests => DataPlane.SearchDebounceTaskForTests;

    protected override void OnInitialized()
    {
        DataPlane = new InventoryDataPlane(
            StoreService,
            ProductService,
            CategoryService,
            AuthState,
            Logger,
            TimeProvider,
            StateHasChanged,
            InvokeAsync,
            ShowToast);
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
        await DataPlane.LoadCategories();
        await DataPlane.LoadProducts();
        await AutoSelectRestockTarget();
    }

    private async Task AutoSelectRestockTarget()
    {
        if (TargetProductId == null || !StoreAccess.CanMutateCatalog) return;

        var target = DataPlane.Products.FirstOrDefault(p => p.Id == TargetProductId.Value);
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

            await DataPlane.SearchAndReloadAsync(string.IsNullOrEmpty(product.Barcode) ? product.Name : product.Barcode);

            var located = DataPlane.Products.FirstOrDefault(p => p.Id == TargetProductId.Value);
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
        await DataPlane.SearchAndReloadAsync(barcode);
    }

    // --- Product Modal ---
    private void OpenCreateProductModal()
    {
        if (!CanMutateCatalogOrSkip()) return;

        isEditingProduct = false;
        editingProductId = null;
        editingProductForModal = null;
        showProductModal = true;
    }

    private void OpenEditProductModal(ProductDto product)
    {
        if (!CanMutateCatalogOrSkip()) return;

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
        await DataPlane.LoadProducts();
        ShowToast(isEditingProduct ? "Producto actualizado" : "Producto creado");
    }

    // --- Product Picker ---
    private void OpenProductPicker()
    {
        if (!CanMutateCatalogOrSkip()) return;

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
        await DataPlane.LoadProducts();
        ShowToast("Productos agregados al inventario");
    }

    // --- Stock Modal ---
    private void OpenStockModal(ProductDto product)
    {
        if (!CanMutateCatalogOrSkip()) return;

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
            var updated = editingStockProduct with { Stock = newStock };
            if (!DataPlane.UpdateProduct(updated))
            {
                editingStockProduct = updated;
            }
        }
        ShowToast("Stock actualizado");
    }

    // --- Price Modal ---
    private void OpenPriceModal(ProductDto product)
    {
        if (!CanMutateCatalogOrSkip()) return;

        editingPriceProduct = product;
        showPriceModal = true;
    }

    // --- Keyboard activation (bug-manager-mouse-only-interactive-elements) ---
    // The price/stock cells are container tds made focusable with tabindex="0"
    // (the whole cell is the click target, so the cell is the keyboard path too);
    // Enter/Space must open the same editor modal a click opens. No nested
    // interactive elements live inside these cells, so no stopPropagation wrapper
    // is needed. KeyActivation carries the full rationale.
    private void HandlePriceCellKeyDown(KeyboardEventArgs e, ProductDto product)
    {
        if (KeyActivation.IsActivationKey(e))
        {
            OpenPriceModal(product);
        }
    }

    private void HandleStockCellKeyDown(KeyboardEventArgs e, ProductDto product)
    {
        if (KeyActivation.IsActivationKey(e))
        {
            OpenStockModal(product);
        }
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
            var updated = editingPriceProduct with { Price = newPrice };
            if (!DataPlane.UpdateProduct(updated))
            {
                editingPriceProduct = updated;
            }
        }
        ShowToast("Precio actualizado");
    }

    // --- Category Modal ---
    private void OpenCategoryManager()
    {
        if (!CanMutateCatalogOrSkip()) return;

        showCategoryModal = true;
    }

    private void CloseCategoryModal()
    {
        showCategoryModal = false;
    }

    private async Task HandleCategorySuccess()
    {
        await DataPlane.LoadCategories();
        ShowToast("Categoría actualizada");
    }

    // --- Delete ---
    private void OpenDeleteConfirm()
    {
        if (!CanMutateCatalogOrSkip()) return;

        showDeleteConfirm = true;
    }

    private void CancelDeleteConfirm()
    {
        showDeleteConfirm = false;
    }

    private async Task ConfirmDeleteProduct()
    {
        if (!CanMutateCatalogOrSkip()) return;
        if (editingProductId == null) return;

        try
        {
            await ProductService.DeleteProductAsync(editingProductId.Value);
            await DataPlane.LoadProducts();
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
        // The data plane tears down the debounce and the request CTSs; order
        // relative to the barcode unsubscription below is not observable.
        DataPlane?.Dispose();
        BarcodeScanService.BarcodeScanned -= OnBarcodeScanned;
    }
}
