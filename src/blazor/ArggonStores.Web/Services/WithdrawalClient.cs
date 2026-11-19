using ArggonStores.Shared.Store;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class WithdrawalClient : IWithdrawalClient
{
    private readonly IApiClient _apiClient;

    public WithdrawalClient(IApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public Task<WithdrawalRequestCreatedDto> CreateAsync(
        WithdrawalRequestCreateRequest request, CancellationToken ct = default)
        => _apiClient.PublicPostAsync<WithdrawalRequestCreatedDto>(
            "api/storefront/withdrawal-requests", request, ct);

    public Task<WithdrawalRequestPublicStatusDto> GetStatusAsync(
        Guid orderId, string claimCode, CancellationToken ct = default)
        => _apiClient.PublicGetAsync<WithdrawalRequestPublicStatusDto>(
            $"api/storefront/withdrawal-requests/{orderId}?claimCode={Uri.EscapeDataString(claimCode)}", ct);

    public async Task<IReadOnlyList<WithdrawalRequestMerchantDto>> GetMerchantListAsync(CancellationToken ct = default)
        => await _apiClient.GetAsync<List<WithdrawalRequestMerchantDto>>(
            "api/storefront/withdrawal-requests/merchant", ct);

    public Task<WithdrawalRequestMerchantDto> AcceptAsync(Guid id, CancellationToken ct = default)
        => _apiClient.PostAsync<WithdrawalRequestMerchantDto>(
            $"api/storefront/withdrawal-requests/merchant/{id}/accept", new { }, ct);

    public Task<WithdrawalRequestMerchantDto> RejectAsync(Guid id, string reason, CancellationToken ct = default)
        => _apiClient.PostAsync<WithdrawalRequestMerchantDto>(
            $"api/storefront/withdrawal-requests/merchant/{id}/reject",
            new WithdrawalRejectRequest { Reason = reason }, ct);

    public Task<WithdrawalRequestMerchantDto> MarkRefundedAsync(
        Guid id, decimal? refundedAmount, CancellationToken ct = default)
        => _apiClient.PostAsync<WithdrawalRequestMerchantDto>(
            $"api/storefront/withdrawal-requests/merchant/{id}/refunded",
            new WithdrawalRefundedRequest { RefundedAmount = refundedAmount }, ct);
}
