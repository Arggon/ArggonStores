using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;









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


    public const string ArtTimeZoneId = "America/Argentina/Buenos_Aires";


    public const string ChannelPending = "Pendiente";


    public const string ChannelEmail = "Correo electrónico";





    public const string ChannelMiSuscripcion = "Mi suscripción";





    public const string DeliveryStatusPending = "Pending";


    public const string PlaceholderTemplateKey = ConstanciaTemplateKeys.Placeholder;

    private SubscriptionConstancia()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid StoreSubscriptionId { get; private set; }
    public Guid CancellationRequestId { get; private set; }

    public string Kind { get; private set; } = string.Empty;
    public string TramiteId { get; private set; } = string.Empty;

    public int Version { get; private set; } = 1;
    public DateTime RequestedAt { get; private set; }

    public DateTime DueByAt { get; private set; }
    public string Channel { get; private set; } = ChannelPending;





    public string DeliveryStatus { get; private set; } = DeliveryStatusPending;

    public string ContentBody { get; private set; } = string.Empty;
    public string TemplateKey { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }






    public DateTime? DecidedAt { get; private set; }

    public DateTime? EffectiveAt { get; private set; }




    public DateOnly RetainUntil { get; private set; }


    public bool LegalHold { get; private set; }

    public static DateOnly ArtCalendarDate(DateTime utc)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(ArtTimeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
        return DateOnly.FromDateTime(local);
    }

    public static DateOnly ComputeDefaultRetainUntil(DateTime createdAtUtc) =>
        ArtCalendarDate(createdAtUtc).AddYears(DefaultRetainYears);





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


    public void ExtendRetainUntil(DateOnly candidate)
    {
        if (candidate < RetainUntil)
            throw new DomainValidationException("RetainUntil may only move later.");
        if (candidate > RetainUntil)
            RetainUntil = candidate;
    }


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





    public void ClearLegalHold()
    {
        if (!LegalHold)
            throw new DomainValidationException("LegalHold is not set.");
        LegalHold = false;
    }
}
