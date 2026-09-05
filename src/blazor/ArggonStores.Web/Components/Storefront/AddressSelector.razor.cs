using Microsoft.AspNetCore.Components;
using ArggonStores.Shared.Account;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components.Storefront;

/// <summary>
/// Saved-address selector for the storefront checkout (openspec
/// add-customer-checkout-profile, task 2.3). Lists the session customer's saved
/// addresses; selecting one raises <see cref="OnAddressSelected"/> so the parent fills
/// the order-local shipping fields. An explicit save action stores the currently entered
/// address on the customer's profile (cross-store, no store scoping) and refreshes the
/// list.
/// </summary>
public partial class AddressSelector : ComponentBase
{
    [Inject]
    private IAddressService AddressService { get; set; } = default!;

    [Inject]
    private ICustomerSessionState CustomerSession { get; set; } = default!;

    [Inject]
    private ILogger<AddressSelector> Logger { get; set; } = default!;

    /// <summary>Address values currently entered in the parent checkout form, used verbatim when saving.</summary>
    [Parameter]
    public CustomerAddressRequest CurrentAddress { get; set; } = new();

    /// <summary>Raised with the chosen saved address so the parent fills its shipping fields.</summary>
    [Parameter]
    public EventCallback<CustomerAddressDto> OnAddressSelected { get; set; }

    [Parameter]
    public string LabelText { get; set; } = "Dirección de envío";

    private IReadOnlyList<CustomerAddressDto> addresses = [];
    private Guid? selectedAddressId;
    private bool isLoading = true;
    private bool isSaving;
    private bool saveChecked;
    private string saveLabel = "";
    private string? saveError;

    protected override async Task OnInitializedAsync()
    {
        await LoadAddressesAsync();
    }

    private async Task LoadAddressesAsync()
    {
        isLoading = true;
        try
        {
            addresses = await AddressService.GetAddressesAsync();
            var initial = addresses.FirstOrDefault(a => a.IsDefault) ?? addresses.FirstOrDefault();
            if (initial != null)
                await SelectAddressAsync(initial);
        }
        catch (Exception ex)
        {
            // Non-fatal: the shopper can still type an address manually in the checkout form.
            Logger.LogWarning(ex, "Failed to load saved addresses for checkout");
            addresses = [];
        }
        finally
        {
            isLoading = false;
        }
    }

    private async Task SelectAddressAsync(CustomerAddressDto address)
    {
        selectedAddressId = address.Id;
        saveChecked = false;
        await OnAddressSelected.InvokeAsync(address);
    }

    private async Task SaveCurrentAddressAsync()
    {
        if (isSaving)
            return;

        isSaving = true;
        saveError = null;
        try
        {
            var saved = await AddressService.CreateAsync(CurrentAddress with { Label = saveLabel });
            await LoadAddressesAsync();
            selectedAddressId = saved.Id;
            saveChecked = false;
            saveLabel = "";

            // No client-side SetDefault call: the server forces the first saved address
            // to be the default (design D2), so the saved payload already reflects it.
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to save address from checkout");
            saveError = "No se pudo guardar la dirección. Intenta de nuevo.";
        }
        finally
        {
            isSaving = false;
        }
    }
}
