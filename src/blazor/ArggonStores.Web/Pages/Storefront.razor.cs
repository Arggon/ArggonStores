using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.JSInterop;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Account;
using ArggonStores.Shared.Store;
using ArggonStores.Shared.Payment;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Pages;

public partial class Storefront : IDisposable
{
    [Inject]
    private ILogger<Storefront> Logger { get; set; } = default!;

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

    [Parameter]
    public string Subdomain { get; set; } = string.Empty;

    private PublicStoreDto? store;

    // Store-configured currency symbol (design D4): from the loaded PublicStoreDto;
    // FormatMoney's overload falls back to "$" when null/whitespace.
    private string? CurrencySymbol => store?.CurrencySymbol;
    private List<StorefrontProductDto> products = new();
    private bool isLoadingProducts = true;

    private bool isRedirecting = false;
    private bool returningFromPayment = false;
    private CheckoutFormModel checkoutModel = new() { FulfillmentMethod = "Delivery" };

    // Central accounts host links render only when configured (task 2.1): in dev the
    // accounts host runs separately (appsettings.Development.json `Accounts:BaseUrl`);
    // unset in an environment means the storefront hides them rather than guessing.
    private string? accountsBaseUrl;

    // Checkout detail form is revealed by "Finalizar Compra" (task 2.2); pre-fill happens
    // when the customer session is authenticated.
    private bool showCheckoutForm = false;
    private ElementReference checkoutCustomerNameInput;
    private bool pendingCheckoutFocus;

    /// <summary>
    /// Order-local, mutable checkout form state. Edits here NEVER write back to the
    /// customer profile — the only profile write from checkout is the explicit
    /// save-address action in <see cref="AddressSelector"/> (task 2.2).
    /// </summary>
    private sealed class CheckoutFormModel
    {
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerEmail { get; set; } = string.Empty;
        public string? CustomerPhone { get; set; }
        public string FulfillmentMethod { get; set; } = "Delivery";
        public string? ShippingAddressLine1 { get; set; }
        public string? ShippingAddressLine2 { get; set; }
        public string? City { get; set; }
        public string? StateOrProvince { get; set; }
        public string? PostalCode { get; set; }
        public string? Notes { get; set; }

        public CreateOrderRequest ToRequest(Guid cartId) => new()
        {
            CartId = cartId,
            CustomerName = CustomerName,
            CustomerEmail = CustomerEmail,
            CustomerPhone = CustomerPhone,
            FulfillmentMethod = FulfillmentMethod,
            ShippingAddressLine1 = ShippingAddressLine1,
            ShippingAddressLine2 = ShippingAddressLine2,
            City = City,
            StateOrProvince = StateOrProvince,
            PostalCode = PostalCode,
            Notes = Notes
        };
    }

    private EcommerceOrderDto? orderConfirmation;
    private string? paymentPreferenceUrl;
    private string? productsLoadError;
    private string? checkoutError;

    private string? paymentReturnOrderId;
    private string? paymentReturnStatus;

    protected override void OnInitialized()
    {
        // Seed the live-region baselines with the state as of the first render, so the
        // first OnChange can diff against it (e.g. a removal from 1 → 0 lines).
        lastSeenItemCount = CartState.Items.Count;
        lastSeenLineErrors = new Dictionary<Guid, CartLineError>(CartState.LineErrors);
        NavigationManager.LocationChanged += HandleLocationChanged;
        CartState.OnChange += HandleCartStateChanged;
        CustomerSession.OnChange += OnCustomerSessionChanged;
        ToastService.OnChange += HandleToastChanged;
    }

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
                Logger.LogWarning(ex, "Error fetching order status");
            }
        }

        // URL page sync (pagination task 3.1): read the ?page= query param before the
        // first load so deep links land on the right page; out-of-range values are
        // clamped after the load reveals the real totalPages.
        var requestedPage = ReadPageFromUri();
        if (requestedPage != 1)
        {
            currentPage = requestedPage;
        }

        searchTimer = new System.Timers.Timer(500);
        searchTimer.Elapsed += async (sender, e) => await InvokeAsync(LoadProducts);
        searchTimer.AutoReset = false;

        CartState.SetSubdomain(Subdomain);
        await CartState.InitializeAsync();
        await LoadCategories();
        await LoadProducts();

        accountsBaseUrl = Configuration.GetValue<string?>("Accounts:BaseUrl");
        await CustomerSession.InitializeAsync();
        ApplyAuthenticatedSession();
    }

    /// <summary>
    /// Pre-fills the checkout form from the customer profile (task 2.2). Only empty
    /// fields are filled, so edits the shopper already made are never clobbered.
    /// </summary>
    private void ApplyAuthenticatedSession()
    {
        if (!CustomerSession.IsAuthenticated || CustomerSession.Customer is null)
            return;

        // Design D3: hand the customer token to the cart sync so the next server upsert
        // stamps the cart with the customer id.
        CartState.SetCustomerToken(CustomerSession.AccessToken);

        var customer = CustomerSession.Customer;
        if (string.IsNullOrWhiteSpace(checkoutModel.CustomerName))
            checkoutModel.CustomerName = customer.FullName;
        if (string.IsNullOrWhiteSpace(checkoutModel.CustomerEmail))
            checkoutModel.CustomerEmail = customer.Email;
        if (string.IsNullOrWhiteSpace(checkoutModel.CustomerPhone))
            checkoutModel.CustomerPhone = customer.Phone;
    }

    // Session became authenticated mid-session (e.g. login on the accounts host, then
    // return to the storefront): pre-fill, rebind the cart, and re-sync so the server
    // cart gets stamped with the customer id — localStorage items survive untouched.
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

    private string CustomerFirstName => CustomerSession.Customer?.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var first, ..] ? first : (CustomerSession.Customer?.FullName ?? string.Empty);

    // Weight-based add flow (issue #263, task 2.2): "Agregar" on a Weight product opens
    // the quantity modal instead of adding directly; unit-based keeps one-click add.
    private StorefrontProductDto? weightModalProduct;

    private void HandleAddClick(StorefrontProductDto product)
    {
        if (product.UnitType == Shared.Cart.CartItem.UnitTypeWeight)
        {
            weightModalProduct = product;
        }
        else
        {
            _ = CartState.AddItem(product);
            // Toast confirms the optimistic local add immediately (design D4); it does
            // not wait for the server sync. The live region announcement above is kept.
            ToastService.Show("Producto agregado al carrito", ToastType.Success);
        }
    }

    private void CloseWeightModal()
    {
        weightModalProduct = null;
    }

    // Addable weight = available stock minus what is already in the cart for this
    // product. Storefront cart lines carry the weight in Quantity (no Weight column).
    private decimal GetWeightMax(StorefrontProductDto product)
    {
        var inCart = CartState.Items
            .Where(i => i.ProductId == product.Id && i.UnitType == Shared.Cart.CartItem.UnitTypeWeight)
            .Sum(i => i.Quantity);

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

        // StorefrontCartState has no AddItem(product, quantity) overload: AddItem steps
        // by QuantityStepFor (0.5 for weight). So create/merge the line via AddItem and
        // set the exact entered weight with the existing absolute UpdateQuantity API.
        var existing = CartState.Items.FirstOrDefault(i => i.ProductId == product.Id)?.Quantity ?? 0m;
        var step = Shared.Cart.CartItem.QuantityStepFor(product.UnitType);

        await CartState.AddItem(product);

        // Skip the second sync when AddItem alone produced the exact requested weight
        // (no prior line and the requested weight equals the step).
        if (existing > 0 || weight != step)
        {
            await CartState.UpdateQuantity(product.Id, existing + weight);
        }

        ToastService.Show("Producto agregado al carrito", ToastType.Success);
        CloseWeightModal();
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
            isLoadingProducts = true;
            productsLoadError = null;
            var storeResult = await StoreService.GetPublicStoreAsync(Subdomain);
            var productResponse = await StorefrontService.GetStorefrontProductsAsync(Subdomain, searchTerm, currentPage, pageSize, selectedCategoryId, productsCts.Token);
            if (requestId != productsRequestId)
            {
                // A newer load superseded this one (rapid page/search/category change);
                // discard the stale response instead of clobbering the UI.
                return;
            }
            if (storeResult.Data != null)
            {
                store = storeResult.Data;
            }
            if (productResponse.Data != null)
            {
                // Deep links beyond the last page (task 3.1): once the real total is
                // known, clamp and reload the clamped page. The recursive call
                // supersedes this request id, so the outer finally won't clear the
                // loading flag early and no further clamping can loop.
                if (currentPage > productResponse.Data.TotalPages && productResponse.Data.TotalPages >= 1)
                {
                    currentPage = productResponse.Data.TotalPages;
                    SyncPageToUrl();
                    await LoadProducts();
                    return;
                }

                products = productResponse.Data.Items.ToList();
                totalPages = productResponse.Data.TotalPages;
            }
            productListAnnouncement = selectedCategoryId is null
                ? $"Mostrando todos los productos ({products.Count})."
                : $"Productos filtrados por categoría ({products.Count}).";
        }
        catch (OperationCanceledException)
        {
            // Cancelled by a newer load or by disposal: not an error, leave the UI as-is.
            return;
        }
        catch (Exception ex)
        {
            // The UI already shows a generic message; log the detail so it reaches diagnostics.
            Logger.LogError(ex, "Error loading products for storefront {Subdomain}", Subdomain);
            productsLoadError = "No se pudieron cargar los productos. Intenta de nuevo más tarde.";
        }
        finally
        {
            if (requestId == productsRequestId)
            {
                isLoadingProducts = false;
                // LocationChanged (back/forward) is a plain .NET event: no automatic
                // re-render like UI event handlers, so refresh the grid explicitly.
                // Disposal cancels the in-flight load while it is still the current
                // request; re-rendering a disposed component throws, so guard it.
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

    // Category chips (task 4.1): categories load once at startup; a failure leaves the
    // list empty (no chips) while the page keeps working — same tolerated-degradation
    // pattern as the payment-preference fetch above. Chips are toggle buttons whose
    // aria-pressed and classes both derive from selectedCategoryId (design D4).
    private async Task LoadCategories()
    {
        try
        {
            var categoriesResult = await StorefrontService.GetStorefrontCategoriesAsync(Subdomain);
            if (categoriesResult.Data != null)
            {
                categories = categoriesResult.Data;
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error loading categories for storefront {Subdomain}", Subdomain);
        }
    }

    private Task SelectCategory(Guid categoryId)
    {
        selectedCategoryId = categoryId;
        currentPage = 1;
        SyncPageToUrl();
        return LoadProducts();
    }

    private Task ClearCategoryFilter()
    {
        selectedCategoryId = null;
        currentPage = 1;
        SyncPageToUrl();
        return LoadProducts();
    }

    // Filter-chip styles: both rendered states come from these constants so the
    // visual style and aria-pressed can never disagree (design D4).
    private const string activeChipClass = "rounded-full border border-primary bg-primary px-5 py-2.5 text-[0.9375rem] font-medium text-on-primary shadow-sm transition-all duration-300 hover:-translate-y-0.5 hover:shadow-md";
    private const string idleChipClass = "rounded-full border border-outline-variant bg-surface-container-lowest px-5 py-2.5 text-[0.9375rem] font-medium text-on-surface-variant shadow-sm transition-all duration-300 hover:-translate-y-0.5 hover:shadow-md hover:bg-surface-container-low";

    private void HandleSearchInput(ChangeEventArgs e)
    {
        searchTerm = e.Value?.ToString() ?? "";
        currentPage = 1;
        // The debounced load still comes from the timer; sync the URL now so the
        // address bar never shows a stale ?page=N once the search settles.
        SyncPageToUrl();
        searchTimer?.Stop();
        searchTimer?.Start();
    }

    private static string GetProductEmoji(Shared.Cart.CartItem item)
    {
        var name = item.ProductName.ToLowerInvariant();

        if (name.Contains("manzana")) return "🍎";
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
        if (name.Contains("pan")) return "🥖";
        if (name.Contains("croissant")) return "🥐";
        if (name.Contains("leche")) return "🥛";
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
        if (name.Contains("jugo") || name.Contains("zumo")) return "🧃";
        if (name.Contains("cerveza")) return "🍺";
        if (name.Contains("vino")) return "🍷";
        if (name.Contains("agua")) return "💧";
        if (name.Contains("chocolate")) return "🍫";
        if (name.Contains("helado")) return "🍦";
        if (name.Contains("galleta")) return "🍪";
        if (name.Contains("miel")) return "🍯";

        return "🛒";
    }

    // Cart quantity editing (issue #263, task 3.1): the stepper's Max already clamps to
    // available stock (line Stock, captured from the product at add time); UpdateQuantity
    // in StorefrontCartState removes the line when the quantity reaches zero.
    private Task HandleCartQuantityChanged(ArggonStores.Shared.Cart.CartItem item, decimal quantity)
        => CartState.UpdateQuantity(item.ProductId, quantity);

    private Task HandleRemoveCartItem(ArggonStores.Shared.Cart.CartItem item)
        => CartState.RemoveItem(item.ProductId);

    // Per-line error banner (task 3.1): "Ajustar a cantidad disponible" applies the
    // server-known quantity (the state falls back to the local stock) and clears the
    // error; "Eliminar artículo" delegates to the ordinary remove path.
    private Task HandleAdjustLineError(Guid productId)
        => CartState.ApplyServerQuantity(productId);

    // The adjust action only makes sense when a quantity is known: either the server
    // reported one, or the insufficient-stock fallback resolved to the line's locally
    // captured stock (non-zero). Without a known quantity the action would no-op.
    private static bool CanAdjustLineError(CartLineError error)
        => error.ServerQuantity is not null;

    // Cart-level error banner ("Generic sync failure"): "Reintentar" re-runs the
    // public gated sync; a successful sync clears CartError inside the state, so no
    // extra clearing logic belongs here.
    private Task HandleCartRetrySync()
        => CartState.SyncCartWithServer();

    // Cart live region (task 3.2): messages live outside the line collection with a
    // stable key, always rendered (empty on first render). This handler fills them
    // from state transitions before rerendering: line errors announce assertively
    // (role="alert"), removals/quantity updates politely (role="status").
    private string liveStatusMessage = string.Empty;

    // Product-list live region (task 4.2): filled after each LoadProducts so filter
    // changes are announced politely without moving focus.
    private string productListAnnouncement = string.Empty;
    private string liveAlertMessage = string.Empty;
    private int lastSeenItemCount;
    private Dictionary<Guid, CartLineError> lastSeenLineErrors = new();

    // Toast host state (task 3.1): the toast's Sequence remounts Toast.razor on
    // rapid successive adds so the entrance animation restarts (design D5).
    // Dismissal is owned by ToastService's auto-dismiss timer (design D2); the
    // component's close button routes back through the service via
    // HandleToastClose, which only dismisses when the closing instance is still
    // the current one — a manual close can overlap the ~300ms exit animation with
    // a new Show, and the stale OnClose must not kill the new toast.
    private long toastSequence;

    private void HandleToastChanged()
    {
        if (ToastService.Current is { } toast)
        {
            toastSequence = toast.Sequence;
            // Spec (announcement region cleared): the toast replaces the prior polite
            // announcement while visible; clearing on show keeps one message channel.
            liveStatusMessage = toast.Message;
        }
        else
        {
            // Toast dismissed (auto or manual): clear the announcement region.
            liveStatusMessage = string.Empty;
        }

        _ = InvokeAsync(StateHasChanged);
    }

    private void HandleToastClose()
    {
        // Staleness policy lives in the service: only dismiss if this instance is
        // still the current toast (a new Show may have replaced it mid-animation).
        if (ToastService.Current is { } toast && ToastService.IsCurrent(toast))
        {
            ToastService.Dismiss();
        }
    }

    private void HandleCartStateChanged()
    {
        var errors = new Dictionary<Guid, CartLineError>(CartState.LineErrors);

        var announcedError = errors.Count > lastSeenLineErrors.Count
            ? errors.FirstOrDefault(e => !lastSeenLineErrors.ContainsKey(e.Key)).Value
            : null;
        liveAlertMessage = announcedError?.DisplayMessage ?? string.Empty;

        var itemCount = CartState.Items.Count;
        liveStatusMessage = itemCount switch
        {
            var n when n < lastSeenItemCount => "Artículo eliminado del carrito.",
            var n when n > lastSeenItemCount => "Producto agregado al carrito.",
            _ => "Cantidad actualizada."
        };

        lastSeenItemCount = itemCount;
        lastSeenLineErrors = errors;

        // Deferred: OnChange can fire synchronously from within an event handler /
        // mutation already in progress, and a nested StateHasChanged there throws.
        _ = InvokeAsync(StateHasChanged);
    }

    // Cap = the line's captured stock. Zero/unknown stock (e.g. server-restored lines
    // before this field is carried end-to-end) does not cap — overselling stays gated
    // server-side (see StorefrontCartState.UpdateQuantity).
    private static decimal GetCartLineMax(ArggonStores.Shared.Cart.CartItem item) => item.Stock > 0 ? item.Stock : decimal.MaxValue;

    private void HandleCheckout()
    {
        showCheckoutForm = true;
        // The checkout form (and its first input) is not in the DOM yet,
        // so defer focusing to OnAfterRenderAsync via a pending flag.
        pendingCheckoutFocus = true;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (pendingCheckoutFocus)
        {
            // Reset before awaiting so a re-render during focus doesn't double-invoke.
            pendingCheckoutFocus = false;
            await checkoutCustomerNameInput.FocusAsync();
        }
    }

    private void CancelCheckout()
    {
        showCheckoutForm = false;
        // Clear any deferred focus so a later render doesn't try to focus the removed input.
        pendingCheckoutFocus = false;
    }

    private void HandleFulfillmentChange(ChangeEventArgs e)
    {
        checkoutModel.FulfillmentMethod = e.Value?.ToString() ?? "Delivery";
    }

    private void HandleAddressSelected(CustomerAddressDto address)
    {
        checkoutModel.ShippingAddressLine1 = address.Line1;
        checkoutModel.ShippingAddressLine2 = address.Line2;
        checkoutModel.City = address.City;
        checkoutModel.StateOrProvince = address.StateOrProvince;
        checkoutModel.PostalCode = address.PostalCode;
    }

    private CustomerAddressRequest BuildCurrentAddressRequest() => new()
    {
        Line1 = checkoutModel.ShippingAddressLine1 ?? string.Empty,
        Line2 = checkoutModel.ShippingAddressLine2,
        City = checkoutModel.City ?? string.Empty,
        StateOrProvince = checkoutModel.StateOrProvince ?? string.Empty,
        PostalCode = checkoutModel.PostalCode
    };

    private string searchTerm = "";
    private Guid? selectedCategoryId;
    private List<StorefrontCategoryDto> categories = new();
    private int currentPage = 1;
    private int pageSize = 24;
    private int totalPages = 1;
    private System.Timers.Timer? searchTimer;

    // Request cancellation + staleness (pagination tasks 2.1/2.2): each LoadProducts
    // gets its own CTS linked to the dispose CTS; a new load cancels the previous one.
    // Because WASM fetches are not abortable, the sequence guard below is what actually
    // keeps stale results out of the UI (design decisions 4 and 5).
    private int productsRequestId;
    private CancellationTokenSource? productsCts;
    private readonly CancellationTokenSource disposeCts = new();

    // URL sync (pagination tasks 3.1/3.2): `page` is the only query param the component
    // owns (search/category are component state per design D3). HandleLocationChanged
    // skips when the parsed page equals the current one — that covers our own
    // replace-navigation from SyncPageToUrl, so back/forward are the only events that
    // trigger a reload from here.
    private void HandleLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        var page = ReadPageFromUri();
        if (page == currentPage)
        {
            return;
        }

        currentPage = page;
        _ = InvokeAsync(LoadProducts);
    }

    private int ReadPageFromUri()
    {
        var query = new Uri(NavigationManager.Uri).Query;
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0 || pair[..separator] != "page")
            {
                continue;
            }

            // Anything non-numeric, zero, or negative falls back to page 1.
            return int.TryParse(pair[(separator + 1)..], out var page) && page >= 1 ? page : 1;
        }

        return 1;
    }

    private void SyncPageToUrl(bool replace = true)
    {
        var uri = new Uri(NavigationManager.Uri);
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        if (currentPage <= 1)
        {
            query.Remove("page");
        }
        else
        {
            query["page"] = currentPage.ToString();
        }

        var newQuery = query.ToString();
        var target = uri.GetLeftPart(UriPartial.Path)
            + (string.IsNullOrEmpty(newQuery) ? string.Empty : "?" + newQuery)
            + uri.Fragment;
        // User-driven page changes push a history entry so the browser back button
        // restores the previous page; programmatic syncs (search/category reset,
        // out-of-range clamp) replace to avoid polluting history.
        NavigationManager.NavigateTo(target, forceLoad: false, replace: replace);
    }

    // Single entry point for pagination controls: one URL update (history push) +
    // one LoadProducts — the LocationChanged handler sees the same page and stays
    // out of the way, so the load never happens twice.
    private async Task ChangePage(int page)
    {
        // Upper clamp mirrors StoreSearch.ChangePageAsync: don't rely solely on the
        // disabled state of the Next button (totalPages may have changed since render).
        var clamped = Math.Clamp(page, 1, Math.Max(1, totalPages));
        if (clamped == currentPage)
        {
            return;
        }

        currentPage = clamped;
        SyncPageToUrl(replace: false);
        await LoadProducts();
    }

    private async Task SubmitOrder()
    {
        checkoutError = null;

        if (CartState.Items.Count == 0)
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
            await CartState.SyncCartWithServer();
            if (!CartState.CurrentCartId.HasValue)
            {
                checkoutError = "Error al sincronizar el carrito. Tus cambios se guardaron localmente.";
                return;
            }

            var order = await StorefrontService.CreateOrderAsync(checkoutModel.ToRequest(CartState.CurrentCartId.Value), Subdomain);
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
                Logger.LogWarning(ex, "Error creating payment preference for order {OrderId}", order.Id);
            }

            // Identity lifecycle is owned by the state class (OpenSpec 241 task 3.1):
            // ClearCart deletes the server cart on success, confirms a 404, or retains
            // the id as a retry handle when the delete fails. This checkout stays on the
            // same storefront, so a retained id can never target a different store.
            await CartState.ClearCart();
        }
        catch (Exception ex)
        {
            checkoutError = "Error al crear la orden. Intenta de nuevo más tarde.";
            Logger.LogWarning(ex, "Error creating order for storefront {Subdomain}", Subdomain);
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
            Logger.LogWarning(ex, "Error starting payment for order {OrderId}", orderConfirmation.Id);
            isRedirecting = false;
        }
    }

    private async Task ResetStore()
    {
        orderConfirmation = null;
        paymentPreferenceUrl = null;
        paymentReturnOrderId = null;
        paymentReturnStatus = null;
        returningFromPayment = false;
        // Deliberately no identity reset here (OpenSpec 241 task 3.1): ResetStore stays on
        // the same subdomain, so a retained cart id (from a failed delete) retries the
        // delete against the same store on the next empty-cart sync — the desired outcome.
        // A cross-store mismatch would surface as a scoped 404, which the sync already
        // treats as a confirmed delete and releases the identity.
        await CartState.ClearCart();
        checkoutModel = new CheckoutFormModel { FulfillmentMethod = "Delivery" };
        NavigationManager.NavigateTo(AppRoutes.MarketplaceStoreDetail(Subdomain), forceLoad: false);
    }

    public void Dispose()
    {
        NavigationManager.LocationChanged -= HandleLocationChanged;
        CartState.OnChange -= HandleCartStateChanged;
        CustomerSession.OnChange -= OnCustomerSessionChanged;
        ToastService.OnChange -= HandleToastChanged;
        searchTimer?.Dispose();
        disposeCts.Cancel();
        disposeCts.Dispose();
        productsCts?.Dispose();
    }
}
