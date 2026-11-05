namespace ArggonStores.Shared.Billing;

/// <summary>Published plan card for /marketplace/planes (#975). Amounts are Factura C final ARS.</summary>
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

/// <summary>
/// Manager-facing subscription snapshot. Paid/Active comes only from the server/DB —
/// never from URL params (#975 / #987).
/// </summary>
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

/// <summary>Cancel / withdraw request. Server owns eligibility (#745 / #973).</summary>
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
    /// <summary>ProblemDetails extension code on failures (e.g. not_eligible, window_closed).</summary>
    public string? Code { get; init; }
}

/// <summary>Public plans page payload. Trial CTAs follow SubscriptionsEnabled (#975).</summary>
public sealed record PublicBillingCatalogDto
{
    public bool SubscriptionsEnabled { get; init; }
    /// <summary>When false, UI must hide baja/arrepentimiento controls (#745 A / #973).</summary>
    public bool SelfServiceCancelEnabled { get; init; }
    /// <summary>When false, UI must hide constancia list/download (#1207).</summary>
    public bool ConstanciaViewEnabled { get; init; }
    public IReadOnlyList<SubscriptionPlanDto> Plans { get; init; } = Array.Empty<SubscriptionPlanDto>();
}

/// <summary>Store-scoped constancia list row for Mi suscripción (#1207). No ContentBody.</summary>
public sealed record SubscriptionConstanciaSummaryDto
{
    public Guid Id { get; init; }
    public string Kind { get; init; } = "";
    public string TramiteId { get; init; } = "";
    public DateTime RequestedAt { get; init; }
    public DateTime CreatedAt { get; init; }
    /// <summary>CreatedAt formatted dd/MM/yyyy HH:mm in America/Argentina/Buenos_Aires.</summary>
    public string IssuedAtArt { get; init; } = "";
}

/// <summary>Store-scoped constancia detail including frozen ContentBody (#1207).</summary>
public sealed record SubscriptionConstanciaDetailDto
{
    public Guid Id { get; init; }
    public string Kind { get; init; } = "";
    public string TramiteId { get; init; } = "";
    public DateTime RequestedAt { get; init; }
    public DateTime CreatedAt { get; init; }
    /// <summary>CreatedAt formatted dd/MM/yyyy HH:mm in America/Argentina/Buenos_Aires.</summary>
    public string IssuedAtArt { get; init; } = "";
    public string ContentBody { get; init; } = "";
    /// <summary>Frozen body rendered as safe HTML for in-app Ver.</summary>
    public string ContentHtml { get; init; } = "";
    public string TemplateKey { get; init; } = "";
}

/// <summary>
/// Hosted MP preapproval start (#973 Slice 3a). Front-end must navigate to <see cref="InitPoint"/>
/// (full page) — never embed a card form with a client-side amount.
/// </summary>
public sealed record StartPreapprovalResponseDto
{
    public string InitPoint { get; init; } = "";
    public string PreapprovalId { get; init; } = "";
}

