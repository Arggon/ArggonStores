using System.Text.Json;
using ArggonStores.Shared.Billing;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public sealed class ReceptorBillingClient(IApiClient api) : IReceptorBillingClient
{
    private const string ProfilePath = "/api/billing/receptor";
    private const string OptionsPath = "/api/billing/receptor/condition-options";

    public Task<ReceptorLoad<ReceptorProfileDto>> GetProfileAsync(CancellationToken ct = default) =>
        LoadAsync<ReceptorProfileDto>(ProfilePath, ct);

    public Task<ReceptorLoad<ReceptorConditionOptionsDto>> GetOptionsAsync(CancellationToken ct = default) =>
        LoadAsync<ReceptorConditionOptionsDto>(OptionsPath, ct);

    public async Task<ReceptorSaveOutcome> SaveAsync(UpdateReceptorProfileRequest request, CancellationToken ct = default)
    {
        try
        {
            var saved = await api.PutAsync<ReceptorProfileDto>(ProfilePath, request, ct);
            return saved is null
                ? new ReceptorSaveOutcome(ReceptorSaveStatus.Error)
                : new ReceptorSaveOutcome(ReceptorSaveStatus.Ok, saved);
        }
        catch (ApiException ex) when (ex.StatusCode == 409)
        {
            return new ReceptorSaveOutcome(ReceptorSaveStatus.Conflict);
        }
        catch (ApiException ex) when (ex.StatusCode == 403)
        {
            return new ReceptorSaveOutcome(ReceptorSaveStatus.Forbidden);
        }
        catch (ApiException ex) when (ex.StatusCode == 400)
        {
            var errors = ParseFieldErrors(ex.ResponseBody);
            return errors.Count == 0
                ? new ReceptorSaveOutcome(ReceptorSaveStatus.Error)
                : new ReceptorSaveOutcome(ReceptorSaveStatus.Invalid, FieldErrors: errors);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new ReceptorSaveOutcome(ReceptorSaveStatus.Error);
        }
    }

    private async Task<ReceptorLoad<T>> LoadAsync<T>(string path, CancellationToken ct) where T : class
    {
        try
        {
            var value = await api.GetAsync<T>(path, ct);
            return value is null ? ReceptorLoad<T>.Failed(ReceptorLoadStatus.Error) : ReceptorLoad<T>.Ok(value);
        }
        catch (ApiException ex) when (ex.StatusCode == 403)
        {
            return ReceptorLoad<T>.Failed(ReceptorLoadStatus.Forbidden);
        }
        catch (ApiException ex) when (ex.StatusCode == 404)
        {
            return ReceptorLoad<T>.Failed(ReceptorLoadStatus.Unavailable);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ReceptorLoad<T>.Failed(ReceptorLoadStatus.Error);
        }
    }

    /// <summary>ValidationProblemDetails <c>errors</c> → first message per field key.</summary>
    internal static Dictionary<string, string> ParseFieldErrors(string? body)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(body))
            return result;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("errors", out var errors)
                || errors.ValueKind != JsonValueKind.Object)
                return result;
            foreach (var field in errors.EnumerateObject())
            {
                var message = field.Value.ValueKind switch
                {
                    JsonValueKind.Array => field.Value.EnumerateArray()
                        .Where(e => e.ValueKind == JsonValueKind.String)
                        .Select(e => e.GetString())
                        .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)),
                    JsonValueKind.String => field.Value.GetString(),
                    _ => null,
                };
                if (!string.IsNullOrWhiteSpace(message))
                    result[field.Name] = message!;
            }
        }
        catch (JsonException)
        {
            // Not a ProblemDetails body — caller falls back to the form-level error.
        }
        return result;
    }
}
