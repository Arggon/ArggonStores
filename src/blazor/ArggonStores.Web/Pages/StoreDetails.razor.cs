using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using ArggonStores.Shared.Store;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Pages;

/// <summary>
/// Admin form for editing the Store entity details (name, address, subdomain and
/// FooterMessage). Follows the StoreSettings page conventions: visible labels,
/// inline field errors, problem-details extraction for server validation errors
/// (e.g. 500-char footer limit, subdomain conflicts) and success toast.
/// Contract: name and subdomain are required and visibly marked; the address is
/// optional — the API's PUT update skips empty values (Store.Update) and the
/// seeder provisions stores with an empty address, so a fresh store can be saved
/// without inventing one.
/// </summary>
public partial class StoreDetails
{
    private const int ValidationStatusCode = 400;

    [Inject]
    private IStoreCrudService StoreCrudService { get; set; } = default!;

    [Inject]
    private IAuthState AuthState { get; set; } = default!;

    [Inject]
    private ILogger<StoreDetails> Logger { get; set; } = default!;

    // 973 S2b follow-up: same read-only UX contract as Inventory/StoreSettings.
    [Inject]
    private IStoreAccessState StoreAccess { get; set; } = default!;

    private bool CanMutateCatalog => StoreAccess.CanMutateCatalog;

    private StoreDto? store;
    private bool loading = true;
    private bool saving;
    private string? loadError;
    private string? toastMessage;
    private ToastType toastType = ToastType.Success;

    private string name = string.Empty;
    private string address = string.Empty;
    private string subdomain = string.Empty;
    // #766: existing stores are grandfathered, so the rule only runs when the name changes.
    private string loadedSubdomain = string.Empty;
    private string? footerMessage;
    private string cuit = string.Empty;
    private string legalName = string.Empty;
    private string ivaCondition = string.Empty;
    private string grossIncomeNumber = string.Empty;
    private string activityStartDate = string.Empty;
    private string? formError;
    private readonly Dictionary<string, string> validationErrors = new();

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var storeId = Guid.TryParse(AuthState.StoreId, out var parsed) ? parsed : Guid.Empty;
            if (storeId == Guid.Empty)
            {
                loadError = "No hay una tienda asociada al usuario actual.";
                return;
            }

            var result = await StoreCrudService.GetStoreAsync(storeId);
            if (result.Data is not null)
            {
                ApplyStore(result.Data);
            }
            else
            {
                loadError = result.Error;
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to load store details");
            loadError = ex.Message;
        }
        finally
        {
            loading = false;
        }
    }

    private void ApplyStore(StoreDto value)
    {
        store = value;
        name = value.Name;
        address = value.Address;
        subdomain = value.Subdomain;
        loadedSubdomain = value.Subdomain;
        footerMessage = value.FooterMessage;
        cuit = value.Cuit ?? string.Empty;
        legalName = value.LegalName ?? string.Empty;
        ivaCondition = value.IvaCondition ?? string.Empty;
        grossIncomeNumber = value.GrossIncomeNumber ?? string.Empty;
        activityStartDate = value.ActivityStartDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
        validationErrors.Clear();
        formError = null;
    }

    private void OnNameChanged(string value) { name = value; validationErrors.Remove(nameof(name)); }
    private void OnAddressChanged(string value) { address = value; validationErrors.Remove(nameof(address)); }
    private void OnSubdomainChanged(string value) { subdomain = value; validationErrors.Remove(nameof(subdomain)); }

    private void OnCuitChanged(string value) { cuit = value; validationErrors.Remove(nameof(cuit)); }
    private void OnLegalNameChanged(string value) { legalName = value; validationErrors.Remove(nameof(legalName)); }
    private void OnIvaConditionChanged(ChangeEventArgs e) { ivaCondition = e.Value?.ToString() ?? string.Empty; }
    private void OnGrossIncomeChanged(string value) { grossIncomeNumber = value; validationErrors.Remove(nameof(grossIncomeNumber)); }
    private void OnActivityStartChanged(string value) { activityStartDate = value; }

    private void OnFooterMessageChanged(ChangeEventArgs e)
    {
        footerMessage = e.Value?.ToString();
        validationErrors.Remove(nameof(footerMessage));
    }

    private async Task Save()
    {
        if (!CanMutateCatalog) return;

        if (store == null || saving)
        {
            return;
        }

        if (!Validate())
        {
            toastMessage = "Corregí los errores antes de guardar.";
            toastType = ToastType.Error;
            return;
        }

        try
        {
            saving = true;
            var request = new UpdateStoreDto
            {
                Name = name.Trim(),
                Address = address.Trim(),
                Subdomain = subdomain.Trim(),
                FooterMessage = footerMessage,
                // Fiscal data: "" clears a field server-side.
                Cuit = CuitRules.Normalize(cuit.Trim()),
                LegalName = legalName.Trim(),
                IvaCondition = ivaCondition,
                GrossIncomeNumber = grossIncomeNumber.Trim(),
                ActivityStartDate = ParseDate(activityStartDate),
                ClearActivityStartDate = string.IsNullOrWhiteSpace(activityStartDate)
            };

            var updated = await StoreCrudService.UpdateStoreAsync(store.Id, request);
            ApplyStore(updated);
            toastMessage = "Detalles de la tienda guardados";
            toastType = ToastType.Success;
        }
        catch (ApiException ex) when (ex.StatusCode == ValidationStatusCode)
        {
            // Server-side validation (e.g. footer longer than 500 chars, subdomain
            // conflict): mirror it onto the matching field, falling back to the banner.
            var footerError = ExtractValidationError(ex, "footer");
            var subdomainError = ExtractValidationError(ex, "subdomain");
            var cuitError = ExtractValidationError(ex, "cuit");
            if (cuitError != null)
            {
                validationErrors[nameof(cuit)] = cuitError;
            }

            if (footerError != null)
            {
                validationErrors[nameof(footerMessage)] = footerError;
            }

            if (subdomainError != null)
            {
                validationErrors[nameof(subdomain)] = subdomainError;
            }

            formError = validationErrors.Count > 0 ? null : ex.Message;
            toastMessage = validationErrors.Values.FirstOrDefault() ?? ex.Message;
            toastType = ToastType.Error;
        }
        catch (Exception ex)
        {
            formError = ex.Message;
            toastMessage = ex.Message;
            toastType = ToastType.Error;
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

        if (string.IsNullOrWhiteSpace(name))
        {
            validationErrors[nameof(name)] = "El nombre de la tienda es obligatorio.";
        }

        // Address stays optional: the API's PUT update ignores empty values
        // (Store.Update) and freshly seeded stores have none, so demanding one
        // here would block saving any other edit (bug
        // bug-store-details-fresh-store-cannot-save).

        if (string.IsNullOrWhiteSpace(subdomain))
        {
            validationErrors[nameof(subdomain)] = "El subdominio es obligatorio.";
        }
        else if (!string.Equals(StoreSubdomain.Normalize(subdomain), StoreSubdomain.Normalize(loadedSubdomain), StringComparison.Ordinal)
                 && StoreSubdomain.Validate(StoreSubdomain.Normalize(subdomain)) is { } subdomainRuleError)
        {
            // Same text the API returns (shared StoreSubdomain).
            validationErrors[nameof(subdomain)] = subdomainRuleError;
        }

        if (!string.IsNullOrWhiteSpace(cuit) && !CuitRules.IsValid(cuit))
        {
            validationErrors[nameof(cuit)] = "El CUIT debe tener 11 dígitos y un dígito verificador válido.";
        }

        if (legalName.Length > 200)
        {
            validationErrors[nameof(legalName)] = "La razón social debe tener como máximo 200 caracteres.";
        }

        if (grossIncomeNumber.Length > 50)
        {
            validationErrors[nameof(grossIncomeNumber)] = "Ingresos Brutos debe tener como máximo 50 caracteres.";
        }

        if (footerMessage is { Length: > 500 })
        {
            validationErrors[nameof(footerMessage)] = "El mensaje del pie de página debe tener como máximo 500 caracteres.";
        }

        return validationErrors.Count == 0;
    }

    private static DateOnly? ParseDate(string value)
        => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    private string? GetFieldError(string field)
    {
        return validationErrors.TryGetValue(field, out var error) ? error : null;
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

        return string.IsNullOrWhiteSpace(problem.Detail) ? null
            : problem.Detail.Contains(fieldFragment, StringComparison.OrdinalIgnoreCase) ? problem.Detail
            : null;
    }

    private void ClearToast()
    {
        toastMessage = null;
    }
}
