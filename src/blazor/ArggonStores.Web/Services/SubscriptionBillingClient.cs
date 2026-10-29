using ArggonStores.Shared.Billing;
using ArggonStores.Web.Models;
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
                ? "Esta acción todavía no está disponible. Si necesitás darte de baja o arrepentirte ahora, escribinos a Contacto y lo gestionamos dentro de las 24 h."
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
        try
        {
            var dto = System.Text.Json.JsonSerializer.Deserialize<SubscriptionActionResultDto>(body);
            if (dto is { Message.Length: > 0 }) return dto.Message;
        }
        catch
        {
            // ignore parse errors
        }
        return body.Length > 280 ? body[..280] : body;
    }
}
