using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using ArggonStores.Shared.Store;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services;

namespace ArggonStores.Web.Pages;

public partial class StoreSettings
{
    private const int ConflictStatusCode = 409;

    [Inject]
    private StoreSettingsService StoreSettingsService { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    private StoreSettingsDto? settings;
    private bool saving;
    private bool connectingOAuth;
    private string? toastMessage;
    private string toastType = "success";

    private bool mercadoPagoEnabled;
    private bool showManualForm;
    private string? manualAccessToken;
    private string? manualPublicKey;
    private string? manualMode;
    private string? formError;
    private readonly Dictionary<string, string> validationErrors = new();

    protected override async Task OnInitializedAsync()
    {
        await LoadSettings();

        var query = Navigation.ToAbsoluteUri(Navigation.Uri).Query;
        if (query.Contains("oauth=success", StringComparison.OrdinalIgnoreCase))
        {
            toastMessage = "Cuenta de Mercado Pago conectada correctamente.";
            toastType = "success";
        }
        else if (query.Contains("oauth=error", StringComparison.OrdinalIgnoreCase))
        {
            toastMessage = "No se pudo conectar la cuenta de Mercado Pago.";
            toastType = "error";
        }
    }

    private async Task LoadSettings()
    {
        try
        {
            var result = await StoreSettingsService.GetSettingsAsync();
            if (!result.IsError && result.Data != null)
            {
                settings = result.Data;
                mercadoPagoEnabled = settings.MercadoPagoEnabled ?? false;
                manualMode = settings.MercadoPagoMode;
                formError = null;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading store settings: {ex.Message}");
        }
    }

    private void ToggleRequireIndependentApprover()
    {
        if (settings != null)
        {
            settings = settings with { RequireIndependentApprover = !settings.RequireIndependentApprover };
        }
    }

    private void ToggleMercadoPagoEnabled()
    {
        mercadoPagoEnabled = !mercadoPagoEnabled;
        formError = null;
    }

    private void ToggleManualForm()
    {
        showManualForm = !showManualForm;
        validationErrors.Clear();
        formError = null;
    }

    private void OnManualAccessTokenChanged(string value) => manualAccessToken = value;

    private void OnManualPublicKeyChanged(string value) => manualPublicKey = value;

    private void OnManualModeChanged(ChangeEventArgs e) => manualMode = e.Value?.ToString();

    private async Task ConnectMercadoPagoAccountAsync()
    {
        if (connectingOAuth)
        {
            return;
        }

        connectingOAuth = true;
        validationErrors.Clear();
        try
        {
            var result = await StoreSettingsService.GetMercadoPagoAuthorizationUrlAsync();
            if (!string.IsNullOrEmpty(result.AuthorizationUrl))
            {
                await JSRuntime.InvokeVoidAsync("window.open", result.AuthorizationUrl, "_blank", "noopener,noreferrer");
            }
            else
            {
                toastMessage = "No se pudo generar el enlace de autorización.";
                toastType = "error";
            }
        }
        catch (Exception ex)
        {
            toastMessage = ex.Message;
            toastType = "error";
        }
        finally
        {
            connectingOAuth = false;
        }
    }

    private async Task Save()
    {
        if (settings == null)
        {
            return;
        }

        if (!Validate())
        {
            toastMessage = "Corrige los errores antes de guardar.";
            toastType = "error";
            return;
        }

        try
        {
            saving = true;
            var request = new UpdateStoreSettingsRequest
            {
                RequireIndependentApprover = settings.RequireIndependentApprover,
                MercadoPagoEnabled = mercadoPagoEnabled,
                MercadoPagoAccessToken = manualAccessToken,
                MercadoPagoPublicKey = manualPublicKey,
                MercadoPagoMode = string.IsNullOrWhiteSpace(manualMode) ? null : manualMode
            };

            await StoreSettingsService.UpdateSettingsAsync(request);
            toastMessage = "Configuración guardada";
            toastType = "success";
            ClearManualForm();
            await LoadSettings();
        }
        catch (ApiException ex) when (ex.StatusCode == ConflictStatusCode)
        {
            toastMessage = ex.Message;
            toastType = "error";
            ClearManualForm();
            await LoadSettings();
        }
        catch (Exception ex)
        {
            toastMessage = ex.Message;
            toastType = "error";
        }
        finally
        {
            saving = false;
        }
    }

    private bool Validate()
    {
        validationErrors.Clear();
        formError = null;

        var hasAccessToken = !string.IsNullOrWhiteSpace(manualAccessToken);
        var hasPublicKey = !string.IsNullOrWhiteSpace(manualPublicKey);

        if (hasAccessToken || hasPublicKey)
        {
            if (!hasAccessToken)
            {
                validationErrors[nameof(manualAccessToken)] = "El Access Token es obligatorio para guardar credenciales manuales.";
            }

            if (!hasPublicKey)
            {
                validationErrors[nameof(manualPublicKey)] = "La Public Key es obligatoria para guardar credenciales manuales.";
            }

            if (!string.IsNullOrWhiteSpace(manualMode) && manualMode != "sandbox" && manualMode != "prod")
            {
                validationErrors[nameof(manualMode)] = "El modo debe ser sandbox o prod.";
            }
        }

        var configuringCredentials = settings!.MercadoPagoConfigured || (hasAccessToken && hasPublicKey);
        if (mercadoPagoEnabled && !configuringCredentials)
        {
            formError = "Para habilitar Mercado Pago primero conectá una cuenta o ingresá las credenciales manuales.";
            return false;
        }

        return validationErrors.Count == 0;
    }

    private string? GetFieldError(string field)
    {
        return validationErrors.TryGetValue(field, out var error) ? error : null;
    }

    private void ClearManualForm()
    {
        manualAccessToken = null;
        manualPublicKey = null;
        validationErrors.Clear();
        formError = null;
        showManualForm = false;
    }

    private void ClearToast()
    {
        toastMessage = null;
    }
}
