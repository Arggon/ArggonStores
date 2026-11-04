using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Ley 24.240 art. 10 ter constancia fehaciente record (#745 B2).
/// Created at self-service cancel; delivery channel wiring waits on #1005 + counsel.
/// Content comes from <c>IConstanciaTemplateRenderer</c> only (no Manager free-text / Note).
/// Retention (#745 B2 retention-purge): RetainUntil = ART(CreatedAt)+5y, may only move later
/// (GREATEST with fiscal FYE+10y); LegalHold blocks destruction; excluded from 90-day purge.
/// Narrow UPDATE: RetainUntil (monotonic), LegalHold, SentAt (set-once). Identity/ContentBody frozen.
/// </summary>
public sealed class SubscriptionConstancia : ITenantScoped
{
    public const int TramiteIdMaxLength = 64;
    public const int KindMaxLength = 32;
    public const int ChannelMaxLength = 32;
    public const int DeliveryStatusMaxLength = 32;
    public const int TemplateKeyMaxLength = 128;
    public const int ContentMaxLength = 8000;
    public const int DefaultRetainYears = 5;
    public const int FiscalArchiveRetainYears = 10;
    public static readonly TimeSpan DeliverySla = TimeSpan.FromHours(72);

    /// <summary>Argentina civil calendar for RetainUntil stamp (Legal + Data agreement).</summary>
    public const string ArtTimeZoneId = "America/Argentina/Buenos_Aires";

    /// <summary>Channel while delivery is not wired (#1005 / counsel).</summary>
    public const string ChannelPending = "Pendiente";

    /// <summary>
    /// Initial delivery status; no status flip in-place — Delivered arrives via SentAt / future event.
    /// Delivery PR must exclude delivered rows from the overdue sweep (L2 / <c>ListOverduePendingAsync</c>).
    /// </summary>
    public const string DeliveryStatusPending = "Pending";

    public const string PlaceholderTemplateKey = "constancia.placeholder.v1";

    private static readonly HashSet<string> AllowedTemplateKeys =
        new(StringComparer.Ordinal) { PlaceholderTemplateKey };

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
    /// <summary>Always <see cref="DeliveryStatusPending"/> at insert (status not flipped in-place).</summary>
    public string DeliveryStatus { get; private set; } = DeliveryStatusPending;
    /// <summary>Rendered body from the controlled template only — never Manager Note free text.</summary>
    public string ContentBody { get; private set; } = string.Empty;
    public string TemplateKey { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }

    /// <summary>When the baja/arrepentimiento was decided (art. 10 ter proof of effect).</summary>
    public DateTime DecidedAt { get; private set; }
    /// <summary>When the decision took effect (sync path: same as <see cref="DecidedAt"/>).</summary>
    public DateTime EffectiveAt { get; private set; }
    /// <summary>When the constancia was delivered; null until #1005 wires a real channel.</summary>
    public DateTime? SentAt { get; private set; }

    /// <summary>
    /// Keep until this ART calendar date (inclusive intent). Stamped at insert as ART(CreatedAt)+5y;
    /// may only move later (fiscal FYE+10y GREATEST). Honored by fail-closed long-retention purge.
    /// </summary>
    public DateOnly RetainUntil { get; private set; }

    /// <summary>When true, destruction / long-retention purge must refuse (fail closed).</summary>
    public bool LegalHold { get; private set; }

    public static DateOnly ArtCalendarDate(DateTime utc)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(ArtTimeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
        return DateOnly.FromDateTime(local);
    }

    public static DateOnly ComputeDefaultRetainUntil(DateTime createdAtUtc) =>
        ArtCalendarDate(createdAtUtc).AddYears(DefaultRetainYears);

    /// <summary>
    /// ContentBody must come from an allowlisted template renderer. Optional
    /// <paramref name="forbiddenFreeText"/> (e.g. cancellation Note) must not appear in the body.
    /// </summary>
    public static void EnsureTemplateRenderedBody(
        string contentBody,
        string templateKey,
        string? forbiddenFreeText = null)
    {
        if (string.IsNullOrWhiteSpace(templateKey) || templateKey.Trim().Length > TemplateKeyMaxLength)
            throw new DomainValidationException($"TemplateKey is required and must be ≤{TemplateKeyMaxLength}.");
        var key = templateKey.Trim();
        if (!AllowedTemplateKeys.Contains(key))
            throw new DomainValidationException($"TemplateKey '{key}' is not an allowlisted constancia template.");
        if (string.IsNullOrWhiteSpace(contentBody) || contentBody.Length > ContentMaxLength)
            throw new DomainValidationException($"ContentBody is required and must be ≤{ContentMaxLength}.");
        // Placeholder seam embeds the key; future Legal renderer must keep TemplateKey visible or update this guard.
        if (!contentBody.Contains(key, StringComparison.Ordinal))
            throw new DomainValidationException("ContentBody must be rendered from the controlled template (template key missing).");
        if (!string.IsNullOrEmpty(forbiddenFreeText)
            && forbiddenFreeText.Trim().Length > 0
            && contentBody.Contains(forbiddenFreeText.Trim(), StringComparison.Ordinal))
            throw new DomainValidationException("ContentBody must not contain Manager free-text (cancellation Note).");
    }

    public static SubscriptionConstancia Create(
        Guid storeId,
        Guid storeSubscriptionId,
        Guid cancellationRequestId,
        string kind,
        string tramiteId,
        DateTime requestedAtUtc,
        string contentBody,
        string templateKey,
        DateTime createdAtUtc,
        DateTime? decidedAtUtc = null,
        DateTime? effectiveAtUtc = null,
        string? forbiddenFreeText = null)
    {
        if (storeId == Guid.Empty || storeSubscriptionId == Guid.Empty || cancellationRequestId == Guid.Empty)
            throw new DomainValidationException("StoreId, StoreSubscriptionId and CancellationRequestId are required.");
        if (kind is not (SubscriptionCancelReasons.Baja or SubscriptionCancelReasons.Arrepentimiento))
            throw new DomainValidationException("Kind must be Baja or Arrepentimiento.");
        if (string.IsNullOrWhiteSpace(tramiteId) || tramiteId.Trim().Length > TramiteIdMaxLength)
            throw new DomainValidationException($"TramiteId is required and must be ≤{TramiteIdMaxLength}.");

        EnsureTemplateRenderedBody(contentBody, templateKey, forbiddenFreeText);

        var requested = DateTime.SpecifyKind(requestedAtUtc, DateTimeKind.Utc);
        var created = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);
        var decided = DateTime.SpecifyKind(decidedAtUtc ?? requested, DateTimeKind.Utc);
        var effective = DateTime.SpecifyKind(effectiveAtUtc ?? decided, DateTimeKind.Utc);
        var retainUntil = ComputeDefaultRetainUntil(created);
        var createdArt = ArtCalendarDate(created);
        if (retainUntil < createdArt)
            throw new DomainValidationException("RetainUntil must be on or after the ART calendar date of CreatedAt.");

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
            DecidedAt = decided,
            EffectiveAt = effective,
            SentAt = null,
            RetainUntil = retainUntil,
            LegalHold = false,
        };
    }

    /// <summary>Monotonic: RetainUntil = GREATEST(current, candidate). Never moves earlier.</summary>
    public void ExtendRetainUntil(DateOnly candidate)
    {
        if (candidate > RetainUntil)
            RetainUntil = candidate;
    }

    /// <summary>When a fiscal document links: RetainUntil = GREATEST(current, FYE + 10y).</summary>
    public void ExtendRetainUntilForFiscalYearEnd(DateOnly fiscalYearEnd)
    {
        ExtendRetainUntil(FiscalArchiveGuards.ComputeRetainUntil(fiscalYearEnd, FiscalArchiveRetainYears));
    }

    public void SetLegalHold()
    {
        LegalHold = true;
    }

    public void ClearLegalHold()
    {
        if (!LegalHold)
            throw new DomainValidationException("LegalHold is not set.");
        LegalHold = false;
    }

    /// <summary>Set-once delivery timestamp (#1005). Frozen after first set.</summary>
    public void MarkSent(DateTime sentAtUtc)
    {
        if (SentAt is not null)
            throw new DomainValidationException("SentAt is already set and cannot change.");
        SentAt = DateTime.SpecifyKind(sentAtUtc, DateTimeKind.Utc);
    }
}
