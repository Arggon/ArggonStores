using ArggonStores.Shared.Store;
using ErrorOr;

namespace ArggonStores.Application.Orders;






public interface IWithdrawalService
{
    Task<ErrorOr<WithdrawalRequestCreatedDto>> CreateAsync(
        WithdrawalRequestCreateRequest request, CancellationToken cancellationToken = default);

    Task<ErrorOr<WithdrawalRequestPublicStatusDto>> GetPublicStatusAsync(
        Guid orderId, string claimCode, CancellationToken cancellationToken = default);

    Task<ErrorOr<IReadOnlyList<WithdrawalRequestMerchantDto>>> ListForStoreAsync(
        Guid storeId, CancellationToken cancellationToken = default);

    Task<ErrorOr<WithdrawalRequestMerchantDto>> AcceptAsync(
        Guid storeId, Guid requestId, CancellationToken cancellationToken = default);

    Task<ErrorOr<WithdrawalRequestMerchantDto>> RejectAsync(
        Guid storeId, Guid requestId, WithdrawalRejectRequest request, CancellationToken cancellationToken = default);

    Task<ErrorOr<WithdrawalRequestMerchantDto>> MarkRefundedAsync(
        Guid storeId, Guid requestId, WithdrawalRefundedRequest request, CancellationToken cancellationToken = default);
}
