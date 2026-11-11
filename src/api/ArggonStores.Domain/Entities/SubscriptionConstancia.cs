using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Ley 24.240 art. 10 ter constancia fehaciente record (#745 B2 / 1005b).
/// Content comes from <c>IConstanciaTemplateRenderer</c> only (no Manager free-text / Note).
/// Retention (#745 B2 retention-purge): RetainUntil = ART(CreatedAt)+5y, may only move later
/// (GREATEST with fiscal FYE+10y); LegalHold blocks destruction; excluded from 90-day purge.
/// Narrow UPDATE: RetainUntil (monotonic), LegalHold. Delivery lives in SubscriptionConstanciaDeliveries.
/// Identity/ContentBody frozen. LegalHold clear only via DEFINER release (DB-enforced).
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

    /// <summary>Channel stamped at create; stays Pendiente (append-only row).</summary>
    public const string ChannelPending = "Pendiente";

    /// <summary>Email delivery channel label (Legal #1173 ChannelLabel / delivery rows).</summary>
    public const string ChannelEmail = "Correo electrónico";

    /// <summary>
    /// In-app durable view channel (#1207). Delivery rows use this when the constancia
    /// is available in Mi suscripción (not email). Distinct from <see cref="ChannelEmail"/>.
    /// </summary>
    public const string ChannelMiSuscripcion = "Mi suscripción";

    /// <summary>
    /// Initial delivery status; delivery facts live in SubscriptionConstanciaDeliveries (not mutated here).
    /// Overdue sweep excludes Delivered Constancia message-type rows (L2 / <c>ListOverduePendingAsync</c>).
    /// </summary>
    public const string DeliveryStatusPending = "Pending";

    /// <summary>Alias for <see cref="ConstanciaTemplateKeys.Placeholder"/> (call sites / tests).</summary>
    public const string PlaceholderTemplateKey = ConstanciaTemplateKeys.Placeholder;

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
    /// <summary>#1210 append-only version: 1 = request-time body; later versions are settle-time decided bodies. Same TramiteId.</summary>
    public int Version { get; private set; } = 1;
    public DateTime RequestedAt { get; private set; }
    /// <summary>RequestedAt + 72h (art. 10 ter SLA).</summary>
    public DateTime DueByAt { get; private set; }
    public string Channel { get; private set; } = ChannelPending;
    /// <summary>
    /// Create-time stamp only (always <see cref="DeliveryStatusPending"/>). Never current delivery state —
    /// readers must use <c>ISubscriptionConstanciaDeliveryRepository.GetDerivedDeliveryStatusAsync</c>
    /// (latest delivery outcome, or Pending when none).
    /// </summary>
    public string DeliveryStatus { get; private set; } = DeliveryStatusPending;
    /// <summary>Rendered body from the controlled template only — never Manager Note free text.</summary>
    public string ContentBody { get; private set; } = string.Empty;
    public string TemplateKey { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }

    /// <summary>
    /// When the baja/arrepentimiento was decided (art. 10 ter proof of effect).
    /// NULL while an arrepentimiento is pending (#745 B2 / #1184 blocker 7): a pending request
    /// must not store a false decision date. The decided version is appended on settle.
    /// </summary>
    public DateTime? DecidedAt { get; private set; }
    /// <summary>When the decision took effect (sync path: same as <see cref="DecidedAt"/>); NULL while pending.</summary>
    public DateTime? EffectiveAt { get; private set; }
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
    /// ContentBody must come from an allowlisted template renderer.
    /// Note free-text is excluded structurally: <c>ConstanciaTemplateModel</c> has no Note member.
    /// </summary>
    public static void EnsureTemplateRenderedBody(
        string contentBody,
        string templateKey)
    {
        if (string.IsNullOrWhiteSpace(templateKey) || templateKey.Trim().Length > TemplateKeyMaxLength)
            throw new DomainValidationException($"TemplateKey is required and must be ≤{TemplateKeyMaxLength}.");
        var key = templateKey.Trim();
        if (!ConstanciaTemplateKeys.Allowed.Contains(key))
            throw new DomainValidationException($"TemplateKey '{key}' is not an allowlisted constancia template.");
        if (string.IsNullOrWhiteSpace(contentBody) || contentBody.Length > ContentMaxLength)
            throw new DomainValidationException($"ContentBody is required and must be ≤{ContentMaxLength}.");
        // Provenance is the allowlisted TemplateKey column (Reviewer N3). Legal art10ter.v1 body has no EmbedMarker.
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
        int version = 1,
        DateTime? decidedAtUtc = null,
        DateTime? effectiveAtUtc = null)
    {
        if (storeId == Guid.Empty || storeSubscriptionId == Guid.Empty || cancellationRequestId == Guid.Empty)
            throw new DomainValidationException("StoreId, StoreSubscriptionId and CancellationRequestId are required.");
        if (kind is not (SubscriptionCancelReasons.Baja or SubscriptionCancelReasons.Arrepentimiento))
            throw new DomainValidationException("Kind must be Baja or Arrepentimiento.");
        if (string.IsNullOrWhiteSpace(tramiteId) || tramiteId.Trim().Length > TramiteIdMaxLength)
            throw new DomainValidationException($"TramiteId is required and must be ≤{TramiteIdMaxLength}.");

        EnsureTemplateRenderedBody(contentBody, templateKey);
        if (version < 1)
            throw new DomainValidationException("Version must be ≥ 1.");


        var requested = DateTime.SpecifyKind(requestedAtUtc, DateTimeKind.Utc);
        var created = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);

        // #1184 blocker 7: an undecided constancia stores NO decision date (no request-time fill).
        // A decided row (baja, or the settle-time version appended after refunds complete) passes
        // both; omitting EffectiveAt mirrors the sync path (effective = decided).
        if (decidedAtUtc is null && effectiveAtUtc is not null)
            throw new DomainValidationException("EffectiveAt requires DecidedAt.");
        DateTime? decided = decidedAtUtc is { } decidedValue
            ? DateTime.SpecifyKind(decidedValue, DateTimeKind.Utc)
            : null;
        DateTime? effective = effectiveAtUtc is { } effectiveValue
            ? DateTime.SpecifyKind(effectiveValue, DateTimeKind.Utc)
            : decided;
        if (decided is { } d1 && effective is { } e1 && e1 < d1)
            throw new DomainValidationException("EffectiveAt must be on or after DecidedAt.");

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
            Version = version,
            RequestedAt = requested,
            DueByAt = requested.Add(DeliverySla),
            Channel = ChannelPending,
            DeliveryStatus = DeliveryStatusPending,
            ContentBody = contentBody,
            TemplateKey = templateKey.Trim(),
            CreatedAt = created,
            DecidedAt = decided,
            EffectiveAt = effective,
            RetainUntil = retainUntil,
            LegalHold = false,
        };
    }

    /// <summary>Monotonic: RetainUntil may only stay or move later. Earlier candidates throw (matches DB trigger).</summary>
    public void ExtendRetainUntil(DateOnly candidate)
    {
        if (candidate < RetainUntil)
            throw new DomainValidationException("RetainUntil may only move later.");
        if (candidate > RetainUntil)
            RetainUntil = candidate;
    }

    /// <summary>When a fiscal document links: RetainUntil = GREATEST(current, FYE + 10y). Earlier FYE is a no-op.</summary>
    public void ExtendRetainUntilForFiscalYearEnd(DateOnly fiscalYearEnd)
    {
        var candidate = FiscalArchiveGuards.ComputeRetainUntil(fiscalYearEnd, FiscalArchiveRetainYears);
        if (candidate > RetainUntil)
            ExtendRetainUntil(candidate);
    }

    public void SetLegalHold()
    {
        LegalHold = true;
    }

    /// <summary>
    /// In-memory clear only. Persistence must go through
    /// <c>subscription_constancia_release_legal_hold</c> (DEFINER); the freeze trigger blocks direct true→false.
    /// </summary>
    public void ClearLegalHold()
    {
        if (!LegalHold)
            throw new DomainValidationException("LegalHold is not set.");
        LegalHold = false;
    }
}
