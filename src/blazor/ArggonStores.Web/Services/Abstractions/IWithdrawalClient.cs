using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Services.Abstractions;






public interface IWithdrawalClient
{
    Task<WithdrawalRequestCreatedDto> CreateAsync(WithdrawalRequestCreateRequest request, CancellationToken ct = default);

    Task<WithdrawalRequestPublicStatusDto> GetStatusAsync(Guid orderId, string claimCode, CancellationToken ct = default);

    Task<IReadOnlyList<WithdrawalRequestMerchantDto>> GetMerchantListAsync(CancellationToken ct = default);

    Task<WithdrawalRequestMerchantDto> AcceptAsync(Guid id, CancellationToken ct = default);

    Task<WithdrawalRequestMerchantDto> RejectAsync(Guid id, string reason, CancellationToken ct = default);

    Task<WithdrawalRequestMerchantDto> MarkRefundedAsync(Guid id, decimal? refundedAmount, CancellationToken ct = default);
}
