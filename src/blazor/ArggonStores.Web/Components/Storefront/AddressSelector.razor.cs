using Microsoft.AspNetCore.Components;
using ArggonStores.Shared.Account;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components.Storefront;









public partial class AddressSelector : ComponentBase
{
    [Inject]
    private IAddressService AddressService { get; set; } = default!;

    [Inject]
    private ICustomerSessionState CustomerSession { get; set; } = default!;

    [Inject]
    private ILogger<AddressSelector> Logger { get; set; } = default!;


    [Parameter]
    public CustomerAddressRequest CurrentAddress { get; set; } = new();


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



        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to save address from checkout");
            saveError = "No se pudo guardar la dirección. Intentá de nuevo.";
        }
        finally
        {
            isSaving = false;
        }
    }
}
