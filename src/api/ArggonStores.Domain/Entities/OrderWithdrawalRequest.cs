using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Buyer arrepentimiento / withdrawal request for a paid storefront order
/// (design-buyer-withdrawal-flow, Disp. 954/2025 arts. 1-5, Ley 24.240 art. 34).
/// The platform records and acknowledges the request and escalates when overdue; the
/// Merchant executes the cancellation/refund in its own Mercado Pago account.
/// </summary>
public class OrderWithdrawalRequest : ITenantScoped
{
    public OrderWithdrawalRequest()
    {
    }

    public OrderWithdrawalRequest(
        Guid id,
        Guid storeId,
        Guid orderId,
        string buyerName,
        string buyerEmail,
        string claimCode,
        DateTime requestedAt,
        TimeSpan merchantResponseWindow,
        string? reason = null)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("Store is required.");
        if (orderId == Guid.Empty)
            throw new DomainValidationException("Order is required.");
        if (string.IsNullOrWhiteSpace(buyerEmail))
            throw new DomainValidationException("Buyer email is required.");
        if (string.IsNullOrWhiteSpace(claimCode))
            throw new DomainValidationException("Claim code is required.");

        Id = id;
        StoreId = storeId;
        OrderId = orderId;
        BuyerName = string.IsNullOrWhiteSpace(buyerName) ? "Comprador" : buyerName.Trim();
        BuyerEmail = buyerEmail.Trim().ToLowerInvariant();
        ClaimCode = claimCode.Trim().ToUpperInvariant();
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        Status = WithdrawalRequestStatus.Requested;
        RequestedAt = requestedAt;
        UpdatedAt = requestedAt;
        MerchantResponseDeadlineAt = requestedAt.Add(merchantResponseWindow);
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid OrderId { get; private set; }
    public string BuyerName { get; private set; } = string.Empty;
    public string BuyerEmail { get; private set; } = string.Empty;
    public string ClaimCode { get; private set; } = string.Empty;
    public WithdrawalRequestStatus Status { get; private set; }
    public string? Reason { get; private set; }
    public string? RejectionReason { get; private set; }
    public DateTime RequestedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime MerchantResponseDeadlineAt { get; private set; }
    public DateTime? ResolvedAt { get; private set; }
    public decimal? RefundedAmount { get; private set; }
    public string? InternalNotes { get; private set; }

    public bool IsOpen => Status is WithdrawalRequestStatus.Requested
        or WithdrawalRequestStatus.MerchantNotified
        or WithdrawalRequestStatus.Accepted
        or WithdrawalRequestStatus.ReturnPending
        or WithdrawalRequestStatus.ReturnReceived;

    public void MarkMerchantNotified(DateTime now)
    {
        EnsureOpen();
        if (Status == WithdrawalRequestStatus.Requested)
        {
            Status = WithdrawalRequestStatus.MerchantNotified;
            UpdatedAt = now;
        }
    }

    public void Accept(DateTime now)
    {
        EnsureOpen();
        Status = WithdrawalRequestStatus.Accepted;
        UpdatedAt = now;
    }

    public void MarkReturnPending(DateTime now)
    {
        EnsureOpen();
        Status = WithdrawalRequestStatus.ReturnPending;
        UpdatedAt = now;
    }

    public void MarkReturnReceived(DateTime now)
    {
        EnsureOpen();
        Status = WithdrawalRequestStatus.ReturnReceived;
        UpdatedAt = now;
    }

    public void Reject(string reason, DateTime now)
    {
        EnsureOpen();
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainValidationException("A rejection reason is required.");

        Status = WithdrawalRequestStatus.Rejected;
        RejectionReason = reason.Trim();
        ResolvedAt = now;
        UpdatedAt = now;
    }

    /// <summary>Refund confirmed (MP webhook reconciliation or merchant attestation).</summary>
    public void Complete(decimal refundedAmount, DateTime now)
    {
        if (refundedAmount < 0)
            throw new DomainValidationException("Refunded amount cannot be negative.");

        Status = WithdrawalRequestStatus.Refunded;
        RefundedAmount = refundedAmount;
        ResolvedAt = now;
        UpdatedAt = now;
    }

    private void EnsureOpen()
    {
        if (!IsOpen)
            throw new DomainValidationException("The withdrawal request is no longer open.");
    }
}
