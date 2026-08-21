using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Payment;

namespace ArggonStores.Web.Pages;

// Partial class generated from Storefront.razor
public partial class Storefront
{
    [Inject]
    private IStoreService StoreService { get; set; } = default!;

    [Inject]
    private IStorefrontService StorefrontService { get; set; } = default!;

    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    [Parameter]
    public string Subdomain { get; set; } = string.Empty;

    private PublicStoreDto? store;
    private List<StorefrontProductDto> products = new();
    private bool isLoadingProducts = true;

    private List<StoreCartLine> cartItems = new();
    private Guid? currentCartId;

    private bool isRedirecting = false;
    private bool returningFromPayment = false;
    private CreateOrderRequest checkoutModel = new() { FulfillmentMethod = "Delivery" };

    private EcommerceOrderDto? orderConfirmation;
    private string? paymentPreferenceUrl;
    private string? productsLoadError;

    private decimal cartSubtotal => cartItems.Sum(i => i.Product.Price * i.Quantity);
    private decimal cartTax => cartItems.Sum(i => (i.Product.Price * i.Quantity) * i.Product.TaxRate);
    private decimal cartTotal => cartSubtotal + cartTax;

    private string? paymentReturnOrderId;
    private string? paymentReturnStatus;

    protected override async Task OnInitializedAsync()
    {
        var uri = NavigationManager.ToAbsoluteUri(NavigationManager.Uri);
        var query = uri.Query;
        if (query.Contains("orderId="))
        {
            var start = query.IndexOf("orderId=") + 8;
            var end = query.IndexOf("&", start);
            paymentReturnOrderId = end == -1 ? query.Substring(start) : query.Substring(start, end - start);
            paymentReturnOrderId = Uri.UnescapeDataString(paymentReturnOrderId);
        }
        if (query.Contains("paymentStatus="))
        {
            var start = query.IndexOf("paymentStatus=") + 14;
            var end = query.IndexOf("&", start);
            paymentReturnStatus = end == -1 ? query.Substring(start) : query.Substring(start, end - start);
            paymentReturnStatus = Uri.UnescapeDataString(paymentReturnStatus);
        }

        if (query.Contains("orderId=") && query.Contains("paymentStatus="))
        {
            returningFromPayment = true;
            try
            {
                if (Guid.TryParse(paymentReturnOrderId, out var orderId))
                {
                    var tokenKey = $"order_token_{orderId}";
                    var savedToken = await JSRuntime.InvokeAsync<string>("localStorage.getItem", tokenKey);
                    if (!string.IsNullOrEmpty(savedToken))
                    {
                        var orderResult = await StorefrontService.GetOrderStatusAsync(savedToken);
                        if (orderResult.Data != null)
                        {
                            orderConfirmation = orderResult.Data;
                            paymentReturnStatus = orderResult.Data.PaymentStatus?.ToLowerInvariant() ?? paymentReturnStatus;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching order status: {ex.Message}");
            }
        }

        searchTimer = new System.Timers.Timer(500);
        searchTimer.Elapsed += async (sender, e) => await InvokeAsync(LoadProducts);
        searchTimer.AutoReset = false;

        await LoadProducts();
        await RestoreCartFromStorage();
    }

    private async Task LoadProducts()
    {
        try
        {
            isLoadingProducts = true;
            productsLoadError = null;
            var storeResult = await StoreService.GetPublicStoreAsync(Subdomain);
            if (storeResult.Data != null)
            {
                store = storeResult.Data;
            }
            var productResponse = await StorefrontService.GetStorefrontProductsAsync(Subdomain, searchTerm, currentPage, pageSize);
            if (productResponse.Data != null)
            {
                products = productResponse.Data.Items.ToList();
                totalPages = productResponse.Data.TotalPages;
            }
        }
        catch
        {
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

    private async Task RestoreCartFromStorage()
    {
        try
        {
            var stored = await JSRuntime.InvokeAsync<string?>("localStorageHelper.getItem", $"storefront_cart_{Subdomain}");
            if (!string.IsNullOrEmpty(stored))
            {
                var data = JsonSerializer.Deserialize<StorefrontCartData>(stored);
                if (data != null)
                {
                    foreach (var item in data.Items)
                    {
                        if (!Guid.TryParse(item.ProductId, out var productGuid))
                            continue;

                        var currentPageProduct = products.FirstOrDefault(p => p.Id == productGuid);
                        cartItems.Add(new StoreCartLine
                        {
                            Product = new StorefrontProductDto
                            {
                                Id = productGuid,
                                Name = item.ProductName ?? currentPageProduct?.Name ?? string.Empty,
                                Barcode = item.Barcode ?? currentPageProduct?.Barcode ?? string.Empty,
                                Price = item.UnitPrice ?? currentPageProduct?.Price ?? 0,
                                TaxRate = item.TaxRate ?? currentPageProduct?.TaxRate ?? 0,
                                UnitType = item.UnitType ?? currentPageProduct?.UnitType ?? "Unit",
                                Description = currentPageProduct?.Description,
                                CategoryName = currentPageProduct?.CategoryName,
                                AvailableStock = currentPageProduct?.AvailableStock ?? 0,
                                InStock = currentPageProduct?.InStock ?? true
                            },
                            Quantity = item.Quantity
                        });
                    }
                }
            }
        }
        catch
        {
        }
    }

    private void PersistCartToStorage()
    {
        if (string.IsNullOrEmpty(Subdomain)) return;

        var storageKey = $"storefront_cart_{Subdomain}";
        if (cartItems.Count == 0)
        {
            _ = JSRuntime.InvokeVoidAsync("localStorageHelper.removeItem", storageKey);
            return;
        }

        var data = new StorefrontCartData
        {
            Items = cartItems.Select(i => new StorefrontCartItemData
            {
                ProductId = i.Product.Id.ToString(),
                ProductName = i.Product.Name,
                Barcode = i.Product.Barcode,
                UnitPrice = i.Product.Price,
                TaxRate = i.Product.TaxRate,
                UnitType = i.Product.UnitType,
                Quantity = i.Quantity
            }).ToList()
        };
        _ = JSRuntime.InvokeVoidAsync("localStorageHelper.setItem", storageKey, JsonSerializer.Serialize(data));
    }

    private class StorefrontCartData
    {
        public List<StorefrontCartItemData> Items { get; set; } = new();
    }

    private class StorefrontCartItemData
    {
        public string ProductId { get; set; } = string.Empty;
        public string? ProductName { get; set; }
        public string? Barcode { get; set; }
        public decimal? UnitPrice { get; set; }
        public decimal? TaxRate { get; set; }
        public string? UnitType { get; set; }
        public decimal Quantity { get; set; }
    }

    private static string FormatMoney(decimal value) => $"${value:N2}";

    private static string GetUnitLabel(string unitType) => unitType switch
    {
        "Weight" => "kg",
        "Volume" => "lt",
        _ => "und"
    };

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
        }
    }

    private string searchTerm = "";
    private int currentPage = 1;
    private int pageSize = 24;
    private int totalPages = 1;
    private System.Timers.Timer? searchTimer;

    private async Task AddToCart(StorefrontProductDto product)
    {
        if (!product.InStock)
        {
            return;
        }

        var step = product.UnitType == "Weight" ? 0.5m : 1m;
        var existingItem = cartItems.FirstOrDefault(i => i.Product.Id == product.Id);

        if (existingItem != null)
        {
            existingItem.Quantity += step;
        }
        else
        {
            cartItems.Add(new StoreCartLine { Product = product, Quantity = step });
        }

        await SyncCartWithServer();
    }

    private async Task UpdateCartItemQuantity(Guid productId, decimal newQuantity)
    {
        if (newQuantity <= 0)
        {
            await RemoveFromCart(productId);
            return;
        }

        var item = cartItems.FirstOrDefault(i => i.Product.Id == productId);
        if (item != null)
        {
            item.Quantity = newQuantity;
            await SyncCartWithServer();
        }
    }

    private async Task RemoveFromCart(Guid productId)
    {
        var item = cartItems.FirstOrDefault(i => i.Product.Id == productId);
        if (item != null)
        {
            cartItems.Remove(item);
            await SyncCartWithServer();
        }
    }

    private async Task SyncCartWithServer()
    {
        checkoutError = null;
        PersistCartToStorage();

        if (cartItems.Count == 0)
        {
            PersistCartToStorage();

            if (!currentCartId.HasValue)
            {
                return;
            }

            try
            {
                await StorefrontService.DeleteCartAsync(currentCartId.Value, Subdomain);
                currentCartId = null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error clearing cart: {ex.Message}");
            }

            return;
        }

        try
        {
            var request = new CreateOrUpdateCartRequest
            {
                CartId = currentCartId,
                Items = cartItems.Select(i => new CartLineRequest
                {
                    ProductId = i.Product.Id,
                    Quantity = i.Quantity
                }).ToList()
            };

            var cart = await StorefrontService.CreateOrUpdateCartAsync(request, Subdomain);
            currentCartId = cart.Id;
            PersistCartToStorage();
        }
        catch (Exception ex)
        {
            var message = ex.Message;
            if (currentCartId.HasValue &&
                (message.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
                 message.Contains("404", StringComparison.OrdinalIgnoreCase) ||
                 message.Contains("Cart not found", StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine($"Server cart {currentCartId} not found, clearing and retrying.");
                currentCartId = null;
                await SyncCartWithServer();
                return;
            }
            checkoutError = "Error al sincronizar el carrito. Tus cambios se guardaron localmente.";
            Console.WriteLine($"Error syncing cart: {ex.Message}");
        }
    }

    private string? checkoutError;

    private async Task SubmitOrder()
    {
        checkoutError = null;

        if (cartItems.Count == 0)
        {
            checkoutError = "Agrega al menos un producto antes de crear un pedido.";
            return;
        }

        if (string.IsNullOrWhiteSpace(checkoutModel.CustomerName) || string.IsNullOrWhiteSpace(checkoutModel.CustomerEmail))
        {
            checkoutError = "El nombre y email del cliente son requeridos.";
            return;
        }

        if (checkoutModel.FulfillmentMethod == "Delivery" &&
            (string.IsNullOrWhiteSpace(checkoutModel.ShippingAddressLine1) ||
             string.IsNullOrWhiteSpace(checkoutModel.City) ||
             string.IsNullOrWhiteSpace(checkoutModel.StateOrProvince)))
        {
            checkoutError = "Los pedidos con delivery requieren dirección, ciudad y provincia.";
            return;
        }

        try
        {
            await SyncCartWithServer();
            if (!string.IsNullOrEmpty(checkoutError) || !currentCartId.HasValue)
            {
                return;
            }

            var order = await StorefrontService.CreateOrderAsync(checkoutModel with { CartId = currentCartId.Value }, Subdomain);
            orderConfirmation = order;

            if (!string.IsNullOrEmpty(order.OrderToken))
            {
                await JSRuntime.InvokeVoidAsync("localStorage.setItem", $"order_token_{order.Id}", order.OrderToken);
            }

            try
            {
                var prefResponse = (PaymentPreferenceResponse)await StorefrontService.CreatePaymentPreferenceAsync(order.Id, order.OrderToken);
                paymentPreferenceUrl = prefResponse.InitPoint;
            }
            catch (Exception ex)
            {
                checkoutError = "La orden se creó pero hubo un error al generar el enlace de pago. Contacta al vendedor.";
                Console.WriteLine($"Error creating payment preference: {ex.Message}");
            }

            cartItems.Clear();
            currentCartId = null;
            PersistCartToStorage();
        }
        catch (Exception ex)
        {
            checkoutError = "Error al crear la orden. Intenta de nuevo más tarde.";
            Console.WriteLine($"Error creating order: {ex.Message}");
        }
    }

    private async Task HandlePayNow()
    {
        if (orderConfirmation == null) return;
        checkoutError = null;
        isRedirecting = true;

        try
        {
            var token = orderConfirmation.OrderToken;
            var response = (PaymentPreferenceResponse)await StorefrontService.CreatePaymentPreferenceAsync(orderConfirmation.Id, token);
            paymentPreferenceUrl = response.InitPoint;

            if (!string.IsNullOrEmpty(paymentPreferenceUrl))
            {
                NavigationManager.NavigateTo(paymentPreferenceUrl, forceLoad: true);
            }
            else
            {
                checkoutError = "No se pudo obtener el link de pago.";
                isRedirecting = false;
            }
        }
        catch (Exception ex)
        {
            checkoutError = "Error inesperado al iniciar el pago.";
            Console.WriteLine($"Error starting payment: {ex.Message}");
            isRedirecting = false;
        }
    }

    private void ResetStore()
    {
        orderConfirmation = null;
        paymentPreferenceUrl = null;
        paymentReturnOrderId = null;
        paymentReturnStatus = null;
        returningFromPayment = false;
        cartItems.Clear();
        currentCartId = null;
        checkoutModel = new CreateOrderRequest { FulfillmentMethod = "Delivery" };
        PersistCartToStorage();
        NavigationManager.NavigateTo(AppRoutes.MarketplaceStoreDetail(Subdomain), forceLoad: false);
    }

    public void Dispose()
    {
        searchTimer?.Dispose();
    }
}
