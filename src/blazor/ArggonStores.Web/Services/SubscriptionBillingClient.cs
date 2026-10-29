using ArggonStores.Shared.Billing;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public sealed class SubscriptionBillingClient(IApiClient api) : ISubscriptionBillingClient
{
    public async Task<IReadOnlyList<SubscriptionPlanDto>> GetPublishedPlansAsync(CancellationToken ct = default)
    {
        try
        {
            var plans = await api.PublicGetAsync<List<SubscriptionPlanDto>>("/api/public/billing/plans", ct);
            return plans ?? (IReadOnlyList<SubscriptionPlanDto>)Array.Empty<SubscriptionPlanDto>();
        }
        catch
        {
            // Fallback catalog mirrors Slice 1 seed so the public page still renders offline/API-down.
            return SubscriptionPlanCatalogFallback.Published;
        }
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
            // Prefer body from the 501 stub when present.
            var msg = string.IsNullOrWhiteSpace(ex.ResponseBody)
                ? "Esta acción todavía no está disponible en el servidor (#973). La pantalla de #975 ya está lista."
                : TryMessage(ex.ResponseBody);
            return new SubscriptionActionResultDto { Ok = false, Message = msg };
        }
        catch (Exception ex)
        {
            return new SubscriptionActionResultDto
            {
                Ok = false,
                Message = string.IsNullOrWhiteSpace(ex.Message)
                    ? "No se pudo completar el trámite. Probá de nuevo en unos minutos."
                    : ex.Message,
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

/// <summary>Seed-aligned fallback when the public plans endpoint is unreachable.</summary>
internal static class SubscriptionPlanCatalogFallback
{
    public static IReadOnlyList<SubscriptionPlanDto> Published { get; } =
    [
        new() { Id = Guid.Parse("a9730000-0000-4000-8000-0000000000b0"), Code = "B0", DisplayName = "Emprendedor", AmountArs = 19999m, VolumeMinArs = 0m, VolumeMaxArs = 1500001m, IsSelfServe = true },
        new() { Id = Guid.Parse("a9730000-0000-4000-8000-0000000000b1"), Code = "B1", DisplayName = "Comercio", AmountArs = 44999m, VolumeMinArs = 1500001m, VolumeMaxArs = 5000001m, IsSelfServe = true },
        new() { Id = Guid.Parse("a9730000-0000-4000-8000-0000000000b2"), Code = "B2", DisplayName = "Pro", AmountArs = 99999m, VolumeMinArs = 5000001m, VolumeMaxArs = 15000001m, IsSelfServe = true },
        new() { Id = Guid.Parse("a9730000-0000-4000-8000-0000000000b3"), Code = "B3", DisplayName = "Empresa", AmountArs = 199999m, VolumeMinArs = 15000001m, VolumeMaxArs = 40000001m, IsSelfServe = true },
        new() { Id = Guid.Parse("a9730000-0000-4000-8000-0000000000b4"), Code = "B4", DisplayName = "Empresa+", AmountArs = 349999m, VolumeMinArs = 40000001m, VolumeMaxArs = null, IsSelfServe = false },
    ];
}
