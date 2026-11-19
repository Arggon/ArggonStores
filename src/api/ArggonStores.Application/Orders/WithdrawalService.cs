using System.Security.Cryptography;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Shared.Store;
using ErrorOr;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Orders;

public sealed class WithdrawalService : IWithdrawalService
{
    private const string ClaimAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int ClaimCodeLength = 8;

    private readonly IOrderRepository _orderRepository;
    private readonly IWithdrawalRequestRepository _withdrawalRepository;
    private readonly IStoreRepository _storeRepository;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _unitOfWork;
    private readonly WithdrawalOptions _options;
    private readonly ILogger<WithdrawalService> _logger;

    public WithdrawalService(
        IOrderRepository orderRepository,
        IWithdrawalRequestRepository withdrawalRepository,
        IStoreRepository storeRepository,
        ITenantContext tenantContext,
        IUnitOfWork unitOfWork,
        IOptions<WithdrawalOptions> options,
        ILogger<WithdrawalService> logger)
    {
        _orderRepository = orderRepository;
        _withdrawalRepository = withdrawalRepository;
        _storeRepository = storeRepository;
        _tenantContext = tenantContext;
        _unitOfWork = unitOfWork;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ErrorOr<WithdrawalRequestCreatedDto>> CreateAsync(
        WithdrawalRequestCreateRequest request, CancellationToken cancellationToken = default)
    {
        if (!_options.WithdrawalRequestsEnabled)
            return Error.NotFound("Withdrawal.Disabled", "Withdrawal requests are not available.");

        EcommerceOrder? order;
        using (_tenantContext.RunAsPlatform("withdrawal-public-order-lookup"))
        {
            order = await _orderRepository.GetByIdForWithdrawalAsync(request.OrderId, cancellationToken);
        }

        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        if (order is null || email.Length == 0
            || !string.Equals(order.CustomerEmail.Trim(), email, StringComparison.OrdinalIgnoreCase))
        {
            // Same answer for unknown order and email mismatch (no enumeration).
            return Error.NotFound("Withdrawal.OrderNotFound", "No encontramos un pedido con esos datos.");
        }

        var store = await _storeRepository.GetByIdAsync(order.StoreId, cancellationToken);
        if (store is null)
            return Error.NotFound("Withdrawal.StoreNotFound", "Store not found.");

        if (order.Status is not (EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled))
            return Error.Validation("Withdrawal.NotPaid",
                "El pedido todavía no está pago o ya no está activo. Si tenés dudas, escribinos.");

        var now = DateTime.UtcNow;
        var windowDays = Math.Max(1, _options.WithdrawalWindowDays);
        var windowStart = order.Status == EcommerceOrderStatus.Fulfilled
            ? order.UpdatedAt
            : order.PaidAt ?? order.CreatedAt;
        if (now > windowStart.AddDays(windowDays))
            return Error.Validation("Withdrawal.OutOfWindow",
                $"El plazo de {windowDays} días para arrepentirte de esta compra ya venció.");

        // Anonymous buyer path: platform scope bypasses the tenant filter; the order id
        // was already resolved and every repository query carries the explicit StoreId.
        using (_tenantContext.RunAsPlatform("withdrawal-public-create"))
        {
            var existing = await _withdrawalRepository.GetOpenByOrderAsync(order.StoreId, order.Id, cancellationToken);
            if (existing is not null)
            {
                return new WithdrawalRequestCreatedDto
                {
                    ClaimCode = existing.ClaimCode,
                    Status = existing.Status.ToString(),
                    RequestedAt = existing.RequestedAt,
                    MerchantResponseDeadlineAt = existing.MerchantResponseDeadlineAt,
                    StoreName = store.Name,
                    StoreEmail = store.Email
                };
            }

            var claimCode = await GenerateClaimCodeAsync(order.StoreId, cancellationToken);
            var withdrawal = new OrderWithdrawalRequest(
                Guid.NewGuid(),
                order.StoreId,
                order.Id,
                string.IsNullOrWhiteSpace(request.Name) ? order.CustomerName : request.Name!,
                email,
                claimCode,
                now,
                TimeSpan.FromHours(Math.Max(1, _options.MerchantResponseHours)),
                request.Reason);

            await _withdrawalRepository.AddAsync(withdrawal, cancellationToken);
            withdrawal.MarkMerchantNotified(now);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Withdrawal request created for order {OrderId} (store {StoreId}, claim {ClaimCode}).",
                order.Id, order.StoreId, withdrawal.ClaimCode);

            return new WithdrawalRequestCreatedDto
            {
                ClaimCode = withdrawal.ClaimCode,
                Status = withdrawal.Status.ToString(),
                RequestedAt = withdrawal.RequestedAt,
                MerchantResponseDeadlineAt = withdrawal.MerchantResponseDeadlineAt,
                StoreName = store.Name,
                StoreEmail = store.Email
            };
        }
    }

    public async Task<ErrorOr<WithdrawalRequestPublicStatusDto>> GetPublicStatusAsync(
        Guid orderId, string claimCode, CancellationToken cancellationToken = default)
    {
        if (!_options.WithdrawalRequestsEnabled)
            return Error.NotFound("Withdrawal.Disabled", "Withdrawal requests are not available.");

        EcommerceOrder? order;
        using (_tenantContext.RunAsPlatform("withdrawal-public-order-lookup"))
        {
            order = await _orderRepository.GetByIdForWithdrawalAsync(orderId, cancellationToken);
        }

        if (order is null)
            return Error.NotFound("Withdrawal.RequestNotFound", "No encontramos esa solicitud.");

        OrderWithdrawalRequest? withdrawal;
        using (_tenantContext.RunAsPlatform("withdrawal-public-status"))
        {
            withdrawal = await _withdrawalRepository.GetOpenByOrderAsync(order.StoreId, orderId, cancellationToken)
                ?? await _withdrawalRepository.GetLatestByOrderAsync(order.StoreId, orderId, cancellationToken);
            if (withdrawal is null
                || !string.Equals(withdrawal.ClaimCode, (claimCode ?? string.Empty).Trim().ToUpperInvariant(), StringComparison.Ordinal))
            {
                return Error.NotFound("Withdrawal.RequestNotFound", "No encontramos esa solicitud.");
            }

            await SyncRefundedAsync(withdrawal, order, cancellationToken);
        }

        var store = await _storeRepository.GetByIdAsync(order.StoreId, cancellationToken);
        return new WithdrawalRequestPublicStatusDto
        {
            ClaimCode = withdrawal.ClaimCode,
            Status = withdrawal.Status.ToString(),
            RequestedAt = withdrawal.RequestedAt,
            MerchantResponseDeadlineAt = withdrawal.MerchantResponseDeadlineAt,
            ResolvedAt = withdrawal.ResolvedAt,
            RejectionReason = withdrawal.RejectionReason,
            RefundedAmount = withdrawal.RefundedAmount,
            StoreName = store?.Name ?? string.Empty,
            StoreEmail = store?.Email,
            MerchantLegalName = store?.LegalName,
            MerchantCuit = store?.Cuit,
            MerchantAddress = store?.Address,
            MerchantPhone = store?.Phone,
            IsOverdue = withdrawal.IsOpen && DateTime.UtcNow > withdrawal.MerchantResponseDeadlineAt
        };
    }

    public async Task<ErrorOr<IReadOnlyList<WithdrawalRequestMerchantDto>>> ListForStoreAsync(
        Guid storeId, CancellationToken cancellationToken = default)
    {
        var requests = await _withdrawalRepository.ListForStoreAsync(storeId, cancellationToken);
        return requests.Select(ToMerchantDto).ToList();
    }

    public async Task<ErrorOr<WithdrawalRequestMerchantDto>> AcceptAsync(
        Guid storeId, Guid requestId, CancellationToken cancellationToken = default)
    {
        var withdrawal = await _withdrawalRepository.GetByIdForStoreAsync(storeId, requestId, cancellationToken);
        if (withdrawal is null)
            return Error.NotFound("Withdrawal.RequestNotFound", "Withdrawal request not found.");

        withdrawal.Accept(DateTime.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ToMerchantDto(withdrawal);
    }

    public async Task<ErrorOr<WithdrawalRequestMerchantDto>> RejectAsync(
        Guid storeId, Guid requestId, WithdrawalRejectRequest request, CancellationToken cancellationToken = default)
    {
        var withdrawal = await _withdrawalRepository.GetByIdForStoreAsync(storeId, requestId, cancellationToken);
        if (withdrawal is null)
            return Error.NotFound("Withdrawal.RequestNotFound", "Withdrawal request not found.");

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Error.Validation("Withdrawal.Reason", "El motivo del rechazo es obligatorio.");

        withdrawal.Reject(request.Reason, DateTime.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ToMerchantDto(withdrawal);
    }

    public async Task<ErrorOr<WithdrawalRequestMerchantDto>> MarkRefundedAsync(
        Guid storeId, Guid requestId, WithdrawalRefundedRequest request, CancellationToken cancellationToken = default)
    {
        var withdrawal = await _withdrawalRepository.GetByIdForStoreAsync(storeId, requestId, cancellationToken);
        if (withdrawal is null)
            return Error.NotFound("Withdrawal.RequestNotFound", "Withdrawal request not found.");

        var order = await _orderRepository.GetByIdForWithdrawalAsync(withdrawal.OrderId, cancellationToken);
        var amount = request.RefundedAmount ?? order?.Total ?? 0m;
        withdrawal.Complete(amount, DateTime.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ToMerchantDto(withdrawal);
    }

    private async Task SyncRefundedAsync(
        OrderWithdrawalRequest withdrawal, EcommerceOrder order, CancellationToken cancellationToken)
    {
        if (!withdrawal.IsOpen || order.Status != EcommerceOrderStatus.Refunded)
            return;

        withdrawal.Complete(order.Total, DateTime.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<string> GenerateClaimCodeAsync(Guid storeId, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var code = RandomNumberGenerator.GetString(ClaimAlphabet, ClaimCodeLength);
            if (!await _withdrawalRepository.ClaimCodeExistsAsync(storeId, code, cancellationToken))
                return code;
        }

        throw new InvalidOperationException("Could not generate a unique withdrawal claim code.");
    }

    private static WithdrawalRequestMerchantDto ToMerchantDto(OrderWithdrawalRequest withdrawal) => new()
    {
        Id = withdrawal.Id,
        OrderId = withdrawal.OrderId,
        BuyerName = withdrawal.BuyerName,
        BuyerEmail = withdrawal.BuyerEmail,
        ClaimCode = withdrawal.ClaimCode,
        Status = withdrawal.Status.ToString(),
        Reason = withdrawal.Reason,
        RejectionReason = withdrawal.RejectionReason,
        RequestedAt = withdrawal.RequestedAt,
        UpdatedAt = withdrawal.UpdatedAt,
        MerchantResponseDeadlineAt = withdrawal.MerchantResponseDeadlineAt,
        ResolvedAt = withdrawal.ResolvedAt,
        RefundedAmount = withdrawal.RefundedAmount
    };
}
