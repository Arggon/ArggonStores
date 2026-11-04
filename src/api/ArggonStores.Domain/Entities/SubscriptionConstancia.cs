using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Ley 24.240 art. 10 ter constancia fehaciente record (#745 B2).
/// Append-only: created at self-service cancel; delivery channel wiring waits on #1005 + counsel.
/// Content comes from <c>IConstanciaTemplateRenderer</c> (placeholder seam until Legal copy lands).
/// </summary>
public sealed class SubscriptionConstancia : ITenantScoped
{
    public const int TramiteIdMaxLength = 64;
    public const int KindMaxLength = 32;
    public const int ChannelMaxLength = 32;
    public const int DeliveryStatusMaxLength = 32;
    public const int TemplateKeyMaxLength = 128;
    public const int ContentMaxLength = 8000;
    public static readonly TimeSpan DeliverySla = TimeSpan.FromHours(72);

    /// <summary>Channel while delivery is not wired (#1005 / counsel).</summary>
    public const string ChannelPending = "Pendiente";

    /// <summary>
    /// Initial delivery status; no UPDATE path — Delivered arrives as a future append-only event.
    /// Delivery PR must exclude delivered rows from the overdue sweep (L2 / <c>ListOverduePendingAsync</c>).
    /// </summary>
    public const string DeliveryStatusPending = "Pending";

    public const string PlaceholderTemplateKey = "constancia.placeholder.v1";

    private SubscriptionConstancia()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid StoreSubscriptionId { get; private set; }
    public Guid CancellationRequestId { get; private set; }
    /// <summary><see cref="SubscriptionCancelReasons.Baja"/> or <see cref="SubscriptionCancelReasons.Arrepentimiento"/>.</summary>
    public string Kind { get; private set; } = string.Empty;
    public string TramiteId { get; private set; } = string.Empty;
    public DateTime RequestedAt { get; private set; }
    /// <summary>RequestedAt + 72h (art. 10 ter SLA).</summary>
    public DateTime DueByAt { get; private set; }
    /// <summary>Always <see cref="ChannelPending"/> until counsel/#1005 wires a real channel.</summary>
    public string Channel { get; private set; } = ChannelPending;
    /// <summary>Always <see cref="DeliveryStatusPending"/> at insert (append-only).</summary>
    public string DeliveryStatus { get; private set; } = DeliveryStatusPending;
    /// <summary>Rendered body from the template seam (placeholders until Legal PR).</summary>
    public string ContentBody { get; private set; } = string.Empty;
    public string TemplateKey { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }

    public static SubscriptionConstancia Create(
        Guid storeId,
        Guid storeSubscriptionId,
        Guid cancellationRequestId,
        string kind,
        string tramiteId,
        DateTime requestedAtUtc,
        string contentBody,
        string templateKey,
        DateTime createdAtUtc)
    {
        if (storeId == Guid.Empty || storeSubscriptionId == Guid.Empty || cancellationRequestId == Guid.Empty)
            throw new DomainValidationException("StoreId, StoreSubscriptionId and CancellationRequestId are required.");
        if (kind is not (SubscriptionCancelReasons.Baja or SubscriptionCancelReasons.Arrepentimiento))
            throw new DomainValidationException("Kind must be Baja or Arrepentimiento.");
        if (string.IsNullOrWhiteSpace(tramiteId) || tramiteId.Trim().Length > TramiteIdMaxLength)
            throw new DomainValidationException($"TramiteId is required and must be ≤{TramiteIdMaxLength}.");
        if (string.IsNullOrWhiteSpace(contentBody) || contentBody.Length > ContentMaxLength)
            throw new DomainValidationException($"ContentBody is required and must be ≤{ContentMaxLength}.");
        if (string.IsNullOrWhiteSpace(templateKey) || templateKey.Trim().Length > TemplateKeyMaxLength)
            throw new DomainValidationException($"TemplateKey is required and must be ≤{TemplateKeyMaxLength}.");

        var requested = DateTime.SpecifyKind(requestedAtUtc, DateTimeKind.Utc);
        var created = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);
        return new SubscriptionConstancia
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            StoreSubscriptionId = storeSubscriptionId,
            CancellationRequestId = cancellationRequestId,
            Kind = kind,
            TramiteId = tramiteId.Trim(),
            RequestedAt = requested,
            DueByAt = requested.Add(DeliverySla),
            Channel = ChannelPending,
            DeliveryStatus = DeliveryStatusPending,
            ContentBody = contentBody,
            TemplateKey = templateKey.Trim(),
            CreatedAt = created,
        };
    }
}
