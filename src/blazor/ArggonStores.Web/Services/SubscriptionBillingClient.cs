using System.Text.Json;
using ArggonStores.Shared.Billing;
using ArggonStores.Web.Models;
using ArggonStores.Web.Serialization;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public sealed class SubscriptionBillingClient(IApiClient api) : ISubscriptionBillingClient
{
    internal const string UnavailableMessage = "Esta acción todavía no está disponible.";
    internal const string GenericFailureMessage = "No se pudo completar el trámite. Probá de nuevo en unos minutos.";
    // Legal (#1164 follow-up): softer missing-código copy. Arrepentimiento variant noted for Legal re-check.
    internal const string MissingCodigoBajaMessage =
        "No pudimos mostrarte el código de trámite. No des por hecha la baja: probá de nuevo en unos minutos.";
    internal const string MissingCodigoArrepentimientoMessage =
        "No pudimos mostrarte el código de trámite. No des por hecho el arrepentimiento: probá de nuevo en unos minutos.";
    internal const int NoteMaxLength = 500;

    public async Task<PublicBillingCatalogDto> GetPublishedCatalogAsync(CancellationToken ct = default)
    {
        try
        {
            var catalog = await api.PublicGetAsync<PublicBillingCatalogDto>("/api/public/billing/plans", ct);
            if (catalog is not null)
                return catalog;
        }
        catch
        {
            // Soft empty catalog — do not invent SubscriptionsEnabled=true or fees for confirm.
        }

        return new PublicBillingCatalogDto
        {
            SubscriptionsEnabled = false,
            SelfServiceCancelEnabled = false,
            ConstanciaViewEnabled = false,
            Plans = Array.Empty<SubscriptionPlanDto>(),
        };
    }

    public async Task<StoreSubscriptionDto?> GetStoreSubscriptionAsync(CancellationToken ct = default)
    {
        try
        {
            return await api.GetAsync<StoreSubscriptionDto>("/api/billing/subscription", ct);
        }
        catch (ApiException ex) when (ex.StatusCode == 404)
        {
            return null;
        }
    }

    public Task<SubscriptionActionResultDto> RequestBajaAsync(SubscriptionCancelRequest request, CancellationToken ct = default) =>
        PostActionAsync("/api/billing/subscription/baja", request, ct);

    public Task<SubscriptionActionResultDto> RequestArrepentimientoAsync(SubscriptionCancelRequest request, CancellationToken ct = default) =>
        PostActionAsync("/api/billing/subscription/arrepentimiento", request, ct);

    private async Task<SubscriptionActionResultDto> PostActionAsync(string path, SubscriptionCancelRequest request, CancellationToken ct)
    {
        try
        {
            return await api.PostAsync<SubscriptionActionResultDto>(path, ClampNote(request), ct);
        }
        catch (ApiException ex) when (ex.StatusCode is 501 or 404)
        {
            // Soft fail for flag-off / stub: always Legal unavailable string (never Contacto / JSON).
            return new SubscriptionActionResultDto { Ok = false, Message = UnavailableMessage };
        }
        catch (ApiException ex) when (ex.StatusCode == 409)
        {
            var code = TryProblemCode(ex.ResponseBody);
            var detail = TryPreferredMessage(ex.ResponseBody);
            return new SubscriptionActionResultDto
            {
                Ok = false,
                Message = string.IsNullOrWhiteSpace(detail) ? GenericFailureMessage : detail,
                Code = code,
            };
        }
        catch (ApiException ex) when (ex.StatusCode is 400 or 429 || ex.StatusCode >= 500)
        {
            return new SubscriptionActionResultDto { Ok = false, Message = GenericFailureMessage };
        }
        catch
        {
            return new SubscriptionActionResultDto { Ok = false, Message = GenericFailureMessage };
        }
    }


    public async Task<IReadOnlyList<SubscriptionConstanciaSummaryDto>> ListConstanciasAsync(CancellationToken ct = default)
    {
        try
        {
            var rows = await api.GetAsync<List<SubscriptionConstanciaSummaryDto>>(
                "/api/billing/subscription/constancias", ct);
            return rows ?? (IReadOnlyList<SubscriptionConstanciaSummaryDto>)Array.Empty<SubscriptionConstanciaSummaryDto>();
        }
        catch (ApiException ex) when (ex.StatusCode is 404 or 403)
        {
            // Flag off / forbidden → empty list (section still gated by catalog flag).
            return Array.Empty<SubscriptionConstanciaSummaryDto>();
        }
        // Network / 5xx: rethrow so the page shows an error instead of empty-state copy (Designer P2).
    }

    public async Task<SubscriptionConstanciaDetailDto?> GetConstanciaAsync(Guid id, CancellationToken ct = default)
    {
        try
        {
            return await api.GetAsync<SubscriptionConstanciaDetailDto>(
                $"/api/billing/subscription/constancias/{id:D}", ct);
        }
        catch (ApiException ex) when (ex.StatusCode is 404 or 403)
        {
            return null;
        }
        catch
        {
            return null;
        }
    }

    public async Task<(byte[] Bytes, string FileName, string ContentType)?> DownloadConstanciaAsync(
        Guid id, CancellationToken ct = default)
    {
        try
        {
            var bytes = await api.GetRawAsync($"/api/billing/subscription/constancias/{id:D}/download", ct);
            return (bytes, $"constancia-{id:N}.pdf", "application/pdf");
        }
        catch (ApiException ex) when (ex.StatusCode is 404 or 403)
        {
            return null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>UI + client clamp; server still enforces 500 / 400 on longer.</summary>
    internal static SubscriptionCancelRequest ClampNote(SubscriptionCancelRequest request)
    {
        if (request.Note is null)
            return request;
        var note = request.Note;
        if (note.Length <= NoteMaxLength)
            return request;
        return request with { Note = note[..NoteMaxLength] };
    }

    private static string? TryPreferredMessage(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        try
        {
            var dto = JsonSerializer.Deserialize<SubscriptionActionResultDto>(body, ClientJsonSerializerOptions.Default);
            if (dto is { Message.Length: > 0 })
                return dto.Message;
        }
        catch
        {
            // ignore parse errors
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                var root = doc.RootElement;
                if (TryJsonString(root, "detail", out var detail))
                    return detail;
                if (TryJsonString(root, "title", out var title))
                    return title;
                if (TryJsonString(root, "message", out var message))
                    return message;
            }
        }
        catch
        {
            // ignore parse errors
        }

        return null;
    }

    private static string? TryProblemCode(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;

            // ASP.NET Core puts extension members at the root ("code": "...").
            if (TryJsonString(root, "code", out var code))
                return code;

            if (root.TryGetProperty("extensions", out var extensions)
                && extensions.ValueKind == JsonValueKind.Object
                && TryJsonString(extensions, "code", out var nested))
            {
                return nested;
            }
        }
        catch
        {
            // ignore
        }

        return null;
    }

    private static bool TryJsonString(JsonElement root, string name, out string value)
    {
        value = "";
        if (!root.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.String)
            return false;
        var s = el.GetString();
        if (string.IsNullOrWhiteSpace(s))
            return false;
        value = s;
        return true;
    }
}
