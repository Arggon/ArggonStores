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




    [Inject]
    private TimeProvider? TimeProvider { get; set; }

    [SupplyParameterFromQuery(Name = "productId")]
    private Guid? TargetProductId { get; set; }




    private bool CanMutateCatalog => StoreAccess.CanMutateCatalog;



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





    internal InventoryDataPlane DataPlane { get; private set; } = null!;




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


    private bool showProductModal = false;
    private bool isEditingProduct = false;
    private Guid? editingProductId;
    private ProductDto? editingProductForModal;


    private bool showDeleteConfirm = false;


    private bool showCategoryModal = false;


    private string? toastMessage;
    private bool toastIsError;


    private bool showProductPicker = false;


    private bool showStockModal = false;
    private ProductDto? editingStockProduct;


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


    private void OpenPriceModal(ProductDto product)
    {
        if (!CanMutateCatalogOrSkip()) return;

        editingPriceProduct = product;
        showPriceModal = true;
    }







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


        DataPlane?.Dispose();
        BarcodeScanService.BarcodeScanned -= OnBarcodeScanned;
    }
}
