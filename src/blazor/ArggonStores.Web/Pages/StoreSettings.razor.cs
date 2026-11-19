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

    // 973 S2b follow-up: catalog/write capabilities hide the mutate actions in
    // read-only states (S2b; Designer PASS #1224). UI only — API StoreAccessGate
    // remains the source of truth.
    [Inject]
    private IStoreAccessState StoreAccess { get; set; } = default!;

    private bool CanMutateCatalog => StoreAccess.CanMutateCatalog;

    private StoreSettingsDto? settings;
    private bool saving;
    // The save button is disabled while saving, which drops focus to <body>;
    // restore it once the re-enabled button has rendered (Designer P2 on #712).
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
    // Field-level error for the card-payment switch (rendered under it and
    // referenced via aria-describedby / aria-invalid).
    private string? formError;
    // Card-payment switch value as last loaded from the server; the "not linked" check
    // only applies to an off-to-on change, mirroring the API.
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

    /// <summary>
    /// Pre-selects the stored timezone; when the store has none, proposes the
    /// browser-detected zone if it is among the curated options (task 6.1).
    /// </summary>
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

            // With no store override, the fallback chain resolves to the browser zone
            // (or UTC); propose it only when it is an option in the curated list.
            if (TimezoneCatalog.ContainsId(zone.Id))
            {
                selectedTimezone = zone.Id;
            }
        }
        catch
        {
            // Deliberate swallow: timezone detection is best-effort (old browser, JS
            // interop unavailable, unknown store id) — the form simply stays unconfigured
            // and the user picks a zone manually. Nothing user-facing failed.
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
                // Top-level navigation (not a popup or fetch): the API start endpoint sets the
                // OAuth nonce cookie as a first-party response, then redirects to MercadoPago.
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
            // The field message is already announced (role=alert); keep the toast generic.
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
            // The saved state is now the baseline for the off-to-on check, even if the
            // reload fails or returns a stale snapshot.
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
            // Server-side validation (e.g. invalid timezone): mirror the panel's
            // inline field-error pattern plus the error toast.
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
            // Only resolve a display zone when we will format an acceptance date.
            // Do not call GetTargetZoneAsync merely for the agreement chrome — that
            // would reintroduce browser-zone probing after a stored timezone was
            // already selected (see StoredTimezone_PreselectsStoredValue_WithoutProposingDefault).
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

    /// <summary>Calendar date of acceptance in the store display zone (DD/MM/yyyy).</summary>
    private string FormatAcceptedDate(DateTimeOffset acceptedAtUtc)
    {
        var zone = displayZone ?? TimeZoneInfo.Utc;
        return DateTimeZone.Format(acceptedAtUtc, "dd/MM/yyyy", zone);
    }
}
