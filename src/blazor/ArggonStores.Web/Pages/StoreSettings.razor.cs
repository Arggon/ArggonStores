using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using ArggonStores.Shared.Store;
using ArggonStores.Web.Models;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Pages;

public partial class StoreSettings
{
    private const int ConflictStatusCode = 409;
    private const int ValidationStatusCode = 400;

    [Inject]
    private IStoreSettingsService StoreSettingsService { get; set; } = default!;

    [Inject]
    private IDateTimeZoneService DateTimeZone { get; set; } = default!;

    [Inject]
    private IAuthState AuthState { get; set; } = default!;

    [Inject]
    private IStoreCrudService StoreCrudService { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    [Inject]
    private ILogger<StoreSettings> Logger { get; set; } = default!;




    [Inject]
    private IStoreAccessState StoreAccess { get; set; } = default!;

    private bool CanMutateCatalog => StoreAccess.CanMutateCatalog;

    private StoreSettingsDto? settings;
    private bool saving;


    private ArggonStores.Web.Components.UI.Button? saveButton;
    private bool restoreSaveFocus;
    private bool connectingOAuth;
    private string? toastMessage;
    private ToastType toastType = ToastType.Success;

    private TimeZoneInfo? displayZone;
    private string? selectedTimezone;

    private bool mercadoPagoEnabled;
    private bool showManualForm;
    private string? manualAccessToken;
    private string? manualPublicKey;
    private string? manualMode;


    private string? formError;


    private bool storedMercadoPagoEnabled;
    private const string GenericSaveErrorToast = "No se pudo guardar. Revisá los errores.";
    private const string MercadoPagoEnabledErrorId = "mp-enabled-error";
    private readonly Dictionary<string, string> validationErrors = new();
    private MerchantAgreementAcceptanceStatusDto? _agreementStatus;
    private bool _agreementLoadFailed;


    protected override async Task OnInitializedAsync()
    {
        await LoadSettings();
        await LoadAgreementAcceptanceAsync();

        var query = Navigation.ToAbsoluteUri(Navigation.Uri).Query;
        if (query.Contains("oauth=success", StringComparison.OrdinalIgnoreCase))
        {
            toastMessage = "Cuenta de Mercado Pago conectada correctamente.";
            toastType = ToastType.Success;
        }
        else if (query.Contains("oauth=error", StringComparison.OrdinalIgnoreCase))
        {
            toastMessage = "No se pudo conectar la cuenta de Mercado Pago.";
            toastType = ToastType.Error;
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
                storedMercadoPagoEnabled = mercadoPagoEnabled;
                manualMode = settings.MercadoPagoMode;
                await InitializeTimezoneSelectionAsync();
                formError = null;
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to load store settings");
        }
    }





    private async Task InitializeTimezoneSelectionAsync()
    {
        validationErrors.Remove(nameof(selectedTimezone));
        selectedTimezone = TimezoneCatalog.ContainsId(settings!.Timezone) ? settings.Timezone : null;

        if (selectedTimezone != null)
        {
            return;
        }

        try
        {
            var storeId = Guid.TryParse(AuthState.StoreId, out var parsed) ? parsed : Guid.Empty;
            var zone = await DateTimeZone.GetTargetZoneAsync(storeId);
            displayZone = zone;



            if (TimezoneCatalog.ContainsId(zone.Id))
            {
                selectedTimezone = zone.Id;
            }
        }
        catch
        {



        }
    }

    private void OnTimezoneChanged(ChangeEventArgs e)
    {
        if (!CanMutateCatalog) return;

        selectedTimezone = e.Value?.ToString();
        validationErrors.Remove(nameof(selectedTimezone));
    }

    private void ToggleRequireIndependentApprover()
    {
        if (!CanMutateCatalog) return;

        if (settings != null)
        {
            settings = settings with { RequireIndependentApprover = !settings.RequireIndependentApprover };
        }
    }

    private void ToggleDeliveryEnabled()
    {
        if (!CanMutateCatalog) return;

        if (settings != null)
        {
            settings = settings with { DeliveryEnabled = !settings.DeliveryEnabled };
            formError = null;
        }
    }

    private void ToggleMercadoPagoEnabled()
    {
        if (!CanMutateCatalog) return;

        mercadoPagoEnabled = !mercadoPagoEnabled;
        formError = null;
    }

    private void ToggleManualForm()
    {
        if (!CanMutateCatalog) return;

        showManualForm = !showManualForm;
        validationErrors.Clear();
        formError = null;
    }

    private void OnManualAccessTokenChanged(string value)
    {
        if (!CanMutateCatalog) return;
        manualAccessToken = value;
    }

    private void OnManualPublicKeyChanged(string value)
    {
        if (!CanMutateCatalog) return;
        manualPublicKey = value;
    }

    private void OnManualModeChanged(ChangeEventArgs e)
    {
        if (!CanMutateCatalog) return;
        manualMode = e.Value?.ToString();
    }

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


                await JSRuntime.InvokeVoidAsync("window.location.assign", result.AuthorizationUrl);
            }
            else
            {
                toastMessage = "No se pudo generar el enlace de autorización.";
                toastType = ToastType.Error;
            }
        }
        catch (Exception ex)
        {
            toastMessage = ex.Message;
            toastType = ToastType.Error;
        }
        finally
        {
            connectingOAuth = false;
        }
    }

    private async Task Save()
    {
        if (!CanMutateCatalog) return;
        if (settings == null)
        {
            return;
        }

        if (!Validate())
        {

            toastMessage = formError is null ? "Corregí los errores antes de guardar." : GenericSaveErrorToast;
            toastType = ToastType.Error;
            return;
        }

        try
        {
            saving = true;
            var request = new UpdateStoreSettingsRequest
            {
                RequireIndependentApprover = settings.RequireIndependentApprover,
                Timezone = string.IsNullOrWhiteSpace(selectedTimezone) ? null : selectedTimezone!.Trim(),
                DeliveryEnabled = settings.DeliveryEnabled,
                MercadoPagoEnabled = mercadoPagoEnabled,
                MercadoPagoAccessToken = manualAccessToken,
                MercadoPagoPublicKey = manualPublicKey,
                MercadoPagoMode = string.IsNullOrWhiteSpace(manualMode) ? null : manualMode
            };

            var saved = await StoreSettingsService.UpdateSettingsAsync(request);
            var savedMercadoPagoEnabled = saved?.MercadoPagoEnabled ?? mercadoPagoEnabled;
            toastMessage = "Configuración guardada";
            toastType = ToastType.Success;
            ClearManualForm();
            await LoadSettings();


            storedMercadoPagoEnabled = savedMercadoPagoEnabled;
        }
        catch (ApiException ex) when (ex.StatusCode == ValidationStatusCode
            && GetProblemCode(ex) == StoreSettingsErrorCodes.MercadoPagoNotLinked)
        {
            formError = StoreSettingsErrorCodes.MercadoPagoNotLinkedMessage;
            toastMessage = GenericSaveErrorToast;
            toastType = ToastType.Error;
        }
        catch (ApiException ex) when (ex.StatusCode == ValidationStatusCode)
        {


            var message = ExtractValidationError(ex, "timezone") ?? ex.Message;
            validationErrors[nameof(selectedTimezone)] = message;
            toastMessage = message;
            toastType = ToastType.Error;
        }
        catch (ApiException ex) when (ex.StatusCode == ConflictStatusCode)
        {
            toastMessage = ex.Message;
            toastType = ToastType.Error;
            ClearManualForm();
            await LoadSettings();
        }
        catch (Exception ex)
        {
            toastMessage = ex.Message;
            toastType = ToastType.Error;
        }
        finally
        {
            saving = false;
            restoreSaveFocus = true;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!restoreSaveFocus || saving || saveButton is null)
        {
            return;
        }

        restoreSaveFocus = false;
        try
        {
            await saveButton.FocusAsync();
        }
        catch (Exception ex)
        {
            Logger.LogDebug(ex, "Could not restore focus to the save button");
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
        if (mercadoPagoEnabled && !storedMercadoPagoEnabled && !configuringCredentials)
        {
            formError = StoreSettingsErrorCodes.MercadoPagoNotLinkedMessage;
            return false;
        }

        return validationErrors.Count == 0;
    }

    private string? GetFieldError(string field)
    {
        return validationErrors.TryGetValue(field, out var error) ? error : null;
    }

    private static string? GetProblemCode(ApiException ex)
    {
        if (ex.TryGetProblemDetails(out var problem)
            && problem?.Extensions is { } extensions
            && extensions.TryGetValue("code", out var code)
            && code.ValueKind == JsonValueKind.String)
        {
            return code.GetString();
        }

        return null;
    }

    private static string? ExtractValidationError(ApiException ex, string fieldFragment)
    {
        if (!ex.TryGetProblemDetails(out var problem))
        {
            return null;
        }

        if (problem!.Errors != null)
        {
            var match = problem.Errors.FirstOrDefault(kv =>
                kv.Key.Contains(fieldFragment, StringComparison.OrdinalIgnoreCase));
            if (match.Value.ValueKind == JsonValueKind.Array && match.Value.GetArrayLength() > 0)
            {
                var first = match.Value[0];
                if (first.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(first.GetString()))
                {
                    return first.GetString();
                }
            }
        }

        return string.IsNullOrWhiteSpace(problem.Detail) ? null : problem.Detail;
    }

    private string FormatUpdatedAt(DateTime updatedAt)
        => DateTimeZone.Format(ToUtc(updatedAt), DateTimeFormats.General, displayZone);

    private static DateTimeOffset ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Local => new DateTimeOffset(value.ToUniversalTime()),
        DateTimeKind.Utc => new DateTimeOffset(value, TimeSpan.Zero),
        _ => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)),
    };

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

    private async Task LoadAgreementAcceptanceAsync()
    {
        _agreementLoadFailed = false;
        _agreementStatus = null;
        if (!Guid.TryParse(AuthState.StoreId, out var storeId) || storeId == Guid.Empty)
        {
            _agreementLoadFailed = true;
            return;
        }

        try
        {
            _agreementStatus = await StoreCrudService.GetAgreementAcceptanceAsync(storeId);




            if (_agreementStatus?.TermsAcceptedAtUtc is not null && displayZone is null)
            {
                if (!string.IsNullOrEmpty(selectedTimezone))
                {
                    try
                    {
                        displayZone = TimeZoneInfo.FindSystemTimeZoneById(selectedTimezone);
                    }
                    catch (TimeZoneNotFoundException)
                    {
                    }
                    catch (InvalidTimeZoneException)
                    {
                    }
                }

                displayZone ??= await DateTimeZone.GetTargetZoneAsync(storeId);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to load Merchant Agreement acceptance for store settings.");
            _agreementLoadFailed = true;
        }
    }


    private string FormatAcceptedDate(DateTimeOffset acceptedAtUtc)
    {
        var zone = displayZone ?? TimeZoneInfo.Utc;
        return DateTimeZone.Format(acceptedAtUtc, "dd/MM/yyyy", zone);
    }
}
