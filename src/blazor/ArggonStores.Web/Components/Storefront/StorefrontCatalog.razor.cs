using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Microsoft.Extensions.Logging;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Components.Storefront;

public partial class StorefrontCatalog : ComponentBase, IDisposable
{
    [Inject]
    private IStorefrontService StorefrontService { get; set; } = default!;

    [Inject]
    private IStorefrontCartState CartState { get; set; } = default!;

    [Inject]
    private ILogger<StorefrontCatalog> Logger { get; set; } = default!;

    [Parameter]
    public PublicStoreDto? Store { get; set; }

    [Parameter]
    public string Subdomain { get; set; } = string.Empty;

    private List<StorefrontProductDto> products = new();
    private bool isLoadingProducts = true;
    private string? productsLoadError;

    private string? checkoutError;

    private string searchTerm = "";
    private int currentPage = 1;
    private int pageSize = 24;
    private int totalPages = 1;
    private System.Timers.Timer? searchTimer;

    protected override void OnInitialized()
    {
        CartState.OnChange += StateHasChanged;
    }

    protected override async Task OnInitializedAsync()
    {
        searchTimer = new System.Timers.Timer(500);
        searchTimer.Elapsed += async (sender, e) => await InvokeAsync(LoadProducts);
        searchTimer.AutoReset = false;

        CartState.SetSubdomain(Subdomain);
        await CartState.InitializeAsync();
        await LoadProducts();
    }

    private async Task LoadProducts()
    {
        try
        {
            isLoadingProducts = true;
            productsLoadError = null;
            var productResponse = await StorefrontService.GetStorefrontProductsAsync(Subdomain, searchTerm, currentPage, pageSize);
            if (productResponse.Data != null)
            {
                products = productResponse.Data.Items.ToList();
                totalPages = productResponse.Data.TotalPages;
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to load products for storefront {Subdomain} at page {Page}", Subdomain, currentPage);
            productsLoadError = "No se pudieron cargar los productos. Intenta de nuevo más tarde.";
        }
        finally
        {
            isLoadingProducts = false;
        }
    }

    private void HandleSearchInput(ChangeEventArgs e)
    {
        searchTerm = e.Value?.ToString() ?? "";
        currentPage = 1;
        searchTimer?.Stop();
        searchTimer?.Start();
    }

    private static string GetProductEmoji(StorefrontProductDto product)
    {
        var name = product.Name.ToLowerInvariant();
        var category = product.CategoryName?.ToLowerInvariant() ?? "";

        if (name.Contains("manzana") || category.Contains("fruta")) return "🍎";
        if (name.Contains("naranja")) return "🍊";
        if (name.Contains("plátano") || name.Contains("banana")) return "🍌";
        if (name.Contains("uva")) return "🍇";
        if (name.Contains("fresa") || name.Contains("frutilla")) return "🍓";
        if (name.Contains("sandía")) return "🍉";
        if (name.Contains("melón")) return "🍈";
        if (name.Contains("pera")) return "🍐";
        if (name.Contains("durazno") || name.Contains("melocotón")) return "🍑";
        if (name.Contains("cereza")) return "🍒";
        if (name.Contains("mango")) return "🥭";
        if (name.Contains("piña") || name.Contains("ananá")) return "🍍";
        if (name.Contains("limón")) return "🍋";
        if (name.Contains("tomate")) return "🍅";
        if (name.Contains("aguacate") || name.Contains("palta")) return "🥑";
        if (name.Contains("lechuga")) return "🥬";
        if (name.Contains("brócoli") || name.Contains("brocoli")) return "🥦";
        if (name.Contains("zanahoria")) return "🥕";
        if (name.Contains("maíz") || name.Contains("choclo")) return "🌽";
        if (name.Contains("papa") || name.Contains("patata")) return "🥔";
        if (name.Contains("cebolla")) return "🧅";
        if (name.Contains("ajo")) return "🧄";
        if (name.Contains("pimiento") || name.Contains("ají")) return "🫑";
        if (name.Contains("pepino")) return "🥒";
        if (name.Contains("pan") || category.Contains("panadería") || category.Contains("panaderia")) return "🥖";
        if (name.Contains("croissant")) return "🥐";
        if (name.Contains("leche") || category.Contains("lácteo") || category.Contains("lacteo")) return "🥛";
        if (name.Contains("queso")) return "🧀";
        if (name.Contains("huevo")) return "🥚";
        if (name.Contains("pollo") || name.Contains("gallina")) return "🍗";
        if (name.Contains("carne") || name.Contains("res") || name.Contains("vacuno")) return "🥩";
        if (name.Contains("cerdo")) return "🥓";
        if (name.Contains("pescado") || name.Contains("salmón")) return "🐟";
        if (name.Contains("camarón") || name.Contains("langostino")) return "🦐";
        if (name.Contains("arroz")) return "🍚";
        if (name.Contains("pasta") || name.Contains("fideo")) return "🍝";
        if (name.Contains("café") || name.Contains("coffee")) return "☕";
        if (name.Contains("té") || name.Contains("te ")) return "🍵";
        if (name.Contains("jugo") || name.Contains("zumo") || category.Contains("bebida")) return "🧃";
        if (name.Contains("cerveza")) return "🍺";
        if (name.Contains("vino")) return "🍷";
        if (name.Contains("agua")) return "💧";
        if (name.Contains("chocolate")) return "🍫";
        if (name.Contains("helado")) return "🍦";
        if (name.Contains("galleta")) return "🍪";
        if (name.Contains("miel")) return "🍯";

        return category switch
        {
            "carnicería" or "carniceria" => "🥩",
            "verduras" or "vegetales" => "🥬",
            "frutas" => "🍎",
            "lácteos" or "lacteos" => "🥛",
            "bebidas" => "🧃",
            "panadería" or "panaderia" => "🥖",
            "snacks" or "golosinas" => "🍪",
            "congelados" => "🧊",
            "limpieza" => "🧴",
            "higiene" => "🧼",
            _ => "🛒"
        };
    }

    private async Task HandleCheckout()
    {
        try
        {
            await JSRuntime.InvokeVoidAsync("alert", "Checkout flow to be implemented");
        }
        catch
        {
            // Deliberate swallow: the alert() is a placeholder for the not-yet-implemented
            // checkout flow; JS interop failures here are expected on teardown and carry
            // no recoverable state (see ASP.NET Core guidance on JS interop failures).
        }
    }

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    // Awaited (OpenSpec 227 sweep, task 6.1): the gated ClearCart syncs with the server and
    // deletes the server-side cart while _currentCartId is still known. The previous
    // fire-and-forget cleared the id first, so the sync saw no identity and never deleted
    // the server cart (orphan). No explicit identity clear here: the state class owns the
    // identity lifecycle (OpenSpec 241 task 3.1) — delete success clears it, failure
    // retains it as the retry handle for the next empty-cart sync.
    public async Task ClearCart()
    {
        await CartState.ClearCart();
    }

    public void Dispose()
    {
        CartState.OnChange -= StateHasChanged;
        searchTimer?.Dispose();
    }
}
