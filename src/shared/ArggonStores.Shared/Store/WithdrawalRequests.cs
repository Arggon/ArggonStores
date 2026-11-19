namespace ArggonStores.Shared.Store;

/// <summary>Anonymous buyer withdrawal (arrepentimiento) request — account not required.</summary>
public sealed class WithdrawalRequestCreateRequest
{
    public Guid OrderId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? Reason { get; set; }
}

public sealed class WithdrawalRequestCreatedDto
{
    public string ClaimCode { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime RequestedAt { get; set; }
    public DateTime MerchantResponseDeadlineAt { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public string? StoreEmail { get; set; }
}

public sealed class WithdrawalRequestPublicStatusDto
{
    public string ClaimCode { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime RequestedAt { get; set; }
    public DateTime MerchantResponseDeadlineAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string? RejectionReason { get; set; }
    public decimal? RefundedAmount { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public string? StoreEmail { get; set; }

    /// <summary>Merchant legal identification shown to the buyer (Ley 24.240 art. 4).</summary>
    public string? MerchantLegalName { get; set; }
    public string? MerchantCuit { get; set; }
    public string? MerchantAddress { get; set; }
    public string? MerchantPhone { get; set; }

    /// <summary>True when the merchant response deadline passed and the request is still open.</summary>
    public bool IsOverdue { get; set; }
}

public sealed class WithdrawalRequestMerchantDto
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public string BuyerName { get; set; } = string.Empty;
    public string BuyerEmail { get; set; } = string.Empty;
    public string ClaimCode { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string? RejectionReason { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime MerchantResponseDeadlineAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public decimal? RefundedAmount { get; set; }
}

public sealed class WithdrawalRejectRequest
{
    public string Reason { get; set; } = string.Empty;
}

public sealed class WithdrawalRefundedRequest
{
    public decimal? RefundedAmount { get; set; }
}
