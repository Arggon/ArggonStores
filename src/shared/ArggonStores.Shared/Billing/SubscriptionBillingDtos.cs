namespace ArggonStores.Shared.Billing;


public sealed record SubscriptionPlanDto
{
    public Guid Id { get; init; }
    public string Code { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public decimal AmountArs { get; init; }
    public string Currency { get; init; } = "ARS";
    public decimal VolumeMinArs { get; init; }
    public decimal? VolumeMaxArs { get; init; }
    public bool IsSelfServe { get; init; }
}





public sealed record StoreSubscriptionDto
{
    public Guid StoreId { get; init; }
    public string Status { get; init; } = "";
    public string? AccessMode { get; init; }
    public string PlanCode { get; init; } = "";
    public string PlanDisplayName { get; init; } = "";
    public decimal PlanAmountArs { get; init; }
    public DateTime TrialStartedAt { get; init; }
    public DateTime TrialEndsAt { get; init; }
    public DateTime? CurrentPeriodEnd { get; init; }
    public DateTime? GraceStartedAt { get; init; }
    public DateTime? ReadOnlySince { get; init; }
    public DateTime? SuspendedSince { get; init; }
    public DateTime? CancelledAt { get; init; }
    public string? CancelReason { get; init; }
    public decimal? VolumeSnapshotArs { get; init; }
    public string? SuggestedPlanCode { get; init; }
    public string? PendingPlanCode { get; init; }
    public decimal? PendingPlanAmountArs { get; init; }
    public DateTime? BandNoticeSentAt { get; init; }
    public DateTime? BandChangeEffectiveAt { get; init; }
    public string? MpCardIdLast4 { get; init; }
    public bool HasPaymentMethod { get; init; }
}


public sealed record SubscriptionCancelRequest
{
    public string Reason { get; init; } = "";
    public string? Note { get; init; }
}

public sealed record SubscriptionActionResultDto
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public string? TramiteId { get; init; }

    public string? Code { get; init; }
}


public sealed record PublicBillingCatalogDto
{
    public bool SubscriptionsEnabled { get; init; }

    public bool SelfServiceCancelEnabled { get; init; }

    public bool ConstanciaViewEnabled { get; init; }
    public IReadOnlyList<SubscriptionPlanDto> Plans { get; init; } = Array.Empty<SubscriptionPlanDto>();
}


public sealed record SubscriptionConstanciaSummaryDto
{
    public Guid Id { get; init; }
    public string Kind { get; init; } = "";
    public string TramiteId { get; init; } = "";
    public DateTime RequestedAt { get; init; }
    public DateTime CreatedAt { get; init; }

    public string IssuedAtArt { get; init; } = "";
}


public sealed record SubscriptionConstanciaDetailDto
{
    public Guid Id { get; init; }
    public string Kind { get; init; } = "";
    public string TramiteId { get; init; } = "";
    public DateTime RequestedAt { get; init; }
    public DateTime CreatedAt { get; init; }

    public string IssuedAtArt { get; init; } = "";
    public string ContentBody { get; init; } = "";

    public string ContentHtml { get; init; } = "";
    public string TemplateKey { get; init; } = "";
}





public sealed record StartPreapprovalResponseDto
{
    public string InitPoint { get; init; } = "";
    public string PreapprovalId { get; init; } = "";
}

