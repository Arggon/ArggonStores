using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// #1093 S4 / ADR-0010 F7/F16 — insert-only PlatformAdmin audit row.
/// No secrets or unnecessary PII: prefer Entra object id; before/after are catalog fields only.
/// </summary>
public sealed class PlatformAudit
{
    private PlatformAudit()
    {
    }

    public Guid Id { get; private set; }
    public DateTime AtUtc { get; private set; }
    /// <summary>Entra object id (oid) — never email/name.</summary>
    public string ActorOid { get; private set; } = string.Empty;
    /// <summary>Entra tenant id (tid) — F12 forensic pin (Security P2-1 / Architect H2).</summary>
    public string ActorTid { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string ResourceType { get; private set; } = string.Empty;
    public string ResourceId { get; private set; } = string.Empty;
    /// <summary>Unix seconds from auth_time when present.</summary>
    public long? AuthTime { get; private set; }
    /// <summary>Joined amr values (e.g. mfa) — no free text.</summary>
    public string? AmrSummary { get; private set; }
    /// <summary>Joined acrs values (Graph authentication-context id).</summary>
    public string? AcrsSummary { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid CorrelationId { get; private set; }
    /// <summary>jsonb catalog snapshot — no secrets/PII.</summary>
    public string? BeforeJson { get; private set; }
    /// <summary>jsonb catalog snapshot — no secrets/PII.</summary>
    public string? AfterJson { get; private set; }

    public static class Actions
    {
        public const string CatalogProductUpdate = "catalog.product.update";
        public const string OperationalPurgeAuthorize = "retention.operational-purge.authorize";
        /// <summary>#1266 ops resolution: NeedsReceptor → Pending with an ART invoice date (audited re-date).</summary>
        public const string InvoiceHookRequeueWithDate = "billing.invoice-hook.requeue-with-date";
        /// <summary>#1266 ops resolution: NeedsReceptor → NotInvoiceable (terminal write-off, reason required).</summary>
        public const string InvoiceHookCloseNotInvoiceable = "billing.invoice-hook.close-not-invoiceable";
    }

    public static class ResourceTypes
    {
        public const string Product = "Product";
        public const string OperationalPurgeAuthorization = "OperationalPurgeAuthorization";
        /// <summary>#1266 — the audited resource is the <c>SubscriptionInvoiceHooks</c> row.</summary>
        public const string SubscriptionInvoiceHook = "SubscriptionInvoiceHook";
    }

    public static PlatformAudit Create(
        DateTime atUtc,
        string actorOid,
        string actorTid,
        string action,
        string resourceType,
        string resourceId,
        long? authTime,
        string? amrSummary,
        string? acrsSummary,
        string reason,
        Guid correlationId,
        string? beforeJson,
        string? afterJson)
    {
        if (string.IsNullOrWhiteSpace(actorOid))
            throw new DomainValidationException("ActorOid is required.");
        if (string.IsNullOrWhiteSpace(actorTid))
            throw new DomainValidationException("ActorTid is required.");
        if (string.IsNullOrWhiteSpace(action))
            throw new DomainValidationException("Action is required.");
        if (string.IsNullOrWhiteSpace(resourceType))
            throw new DomainValidationException("ResourceType is required.");
        if (string.IsNullOrWhiteSpace(resourceId))
            throw new DomainValidationException("ResourceId is required.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainValidationException("Reason is required.");
        if (reason.Trim().Length > 512)
            throw new DomainValidationException("Reason must be at most 512 characters.");

        return new PlatformAudit
        {
            Id = Guid.NewGuid(),
            AtUtc = DateTime.SpecifyKind(atUtc, DateTimeKind.Utc),
            ActorOid = actorOid.Trim(),
            ActorTid = actorTid.Trim(),
            Action = action.Trim(),
            ResourceType = resourceType.Trim(),
            ResourceId = resourceId.Trim(),
            AuthTime = authTime,
            AmrSummary = string.IsNullOrWhiteSpace(amrSummary) ? null : amrSummary.Trim(),
            AcrsSummary = string.IsNullOrWhiteSpace(acrsSummary) ? null : acrsSummary.Trim(),
            Reason = reason.Trim(),
            CorrelationId = correlationId == Guid.Empty ? Guid.NewGuid() : correlationId,
            BeforeJson = beforeJson,
            AfterJson = afterJson,
        };
    }
}
