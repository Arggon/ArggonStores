using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;





public sealed class PlatformAudit
{
    private PlatformAudit()
    {
    }

    public Guid Id { get; private set; }
    public DateTime AtUtc { get; private set; }

    public string ActorOid { get; private set; } = string.Empty;

    public string ActorTid { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string ResourceType { get; private set; } = string.Empty;
    public string ResourceId { get; private set; } = string.Empty;

    public long? AuthTime { get; private set; }

    public string? AmrSummary { get; private set; }

    public string? AcrsSummary { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid CorrelationId { get; private set; }

    public string? BeforeJson { get; private set; }

    public string? AfterJson { get; private set; }

    public static class Actions
    {
        public const string CatalogProductUpdate = "catalog.product.update";
        public const string OperationalPurgeAuthorize = "retention.operational-purge.authorize";

        public const string InvoiceHookRequeueWithDate = "billing.invoice-hook.requeue-with-date";

        public const string InvoiceHookCloseNotInvoiceable = "billing.invoice-hook.close-not-invoiceable";
    }

    public static class ResourceTypes
    {
        public const string Product = "Product";
        public const string OperationalPurgeAuthorization = "OperationalPurgeAuthorization";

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
