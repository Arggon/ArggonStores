using ArggonStores.Shared.Store;
using ErrorOr;

namespace ArggonStores.Application.Orders;

/// <summary>
/// Buyer withdrawal (arrepentimiento) MVP (#749):
/// the Platform records and acknowledges the request; the Merchant executes the
/// cancellation/refund in its own Mercado Pago account. No custody, no platform refunds.
/// </summary>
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
