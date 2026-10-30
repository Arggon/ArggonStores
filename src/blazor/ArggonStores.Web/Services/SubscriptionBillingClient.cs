using System.Text.Json;
using ArggonStores.Shared.Billing;
using ArggonStores.Web.Models;
using ArggonStores.Web.Serialization;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public sealed class SubscriptionBillingClient(IApiClient api) : ISubscriptionBillingClient
{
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
            return await api.PostAsync<SubscriptionActionResultDto>(path, request, ct);
        }
        catch (ApiException ex) when (ex.StatusCode is 501 or 404)
        {
            var msg = string.IsNullOrWhiteSpace(ex.ResponseBody)
                ? "Esta acción todavía no está disponible."
                : TryMessage(ex.ResponseBody);
            return new SubscriptionActionResultDto { Ok = false, Message = msg };
        }
        catch
        {
            return new SubscriptionActionResultDto
            {
                Ok = false,
                Message = "No se pudo completar el trámite. Probá de nuevo en unos minutos.",
            };
        }
    }

    private static string TryMessage(string body)
    {
        // Prefer the action DTO message (API 501 returns this). Use the real client
        // options so camelCase "message" binds — bare Deserialize left Message empty
        // and the UI alert then showed the raw JSON body (QA on flag-on path).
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
                // JSON object without a usable field — never dump raw JSON into the alert.
                return "Esta acción todavía no está disponible.";
            }
        }
        catch
        {
            // ignore parse errors
        }

        return body.Length > 280 ? body[..280] : body;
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
