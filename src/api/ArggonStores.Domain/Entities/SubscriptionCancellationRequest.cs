using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;







public sealed class SubscriptionCancellationRequest : ITenantScoped
{
    public const int NoteMaxLength = 500;
    public const int TramiteIdMaxLength = 64;
    public const int KindMaxLength = 32;
    public static readonly TimeSpan HandlingSla = TimeSpan.FromHours(24);

    private SubscriptionCancellationRequest()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid StoreSubscriptionId { get; private set; }

    public string Kind { get; private set; } = string.Empty;

    public string TramiteId { get; private set; } = string.Empty;
    public Guid? RequestedByUserId { get; private set; }
    public DateTime RequestedAt { get; private set; }

    public DateTime HandledAt { get; private set; }

    public DateTime HandlingDeadlineAt { get; private set; }




    public string? Note { get; private set; }

    public string? MpPreapprovalId { get; private set; }

    public static SubscriptionCancellationRequest Create(
        Guid storeId,
        Guid storeSubscriptionId,
        string kind,
        string tramiteId,
        DateTime requestedAtUtc,
        Guid? requestedByUserId,
        string? note,
        string? mpPreapprovalId)
    {
        if (storeId == Guid.Empty || storeSubscriptionId == Guid.Empty)
            throw new DomainValidationException("StoreId and StoreSubscriptionId are required.");
        if (kind is not (SubscriptionCancelReasons.Baja or SubscriptionCancelReasons.Arrepentimiento))
            throw new DomainValidationException("Kind must be Baja or Arrepentimiento.");
        if (string.IsNullOrWhiteSpace(tramiteId) || tramiteId.Trim().Length > TramiteIdMaxLength)
            throw new DomainValidationException($"TramiteId is required and must be ≤{TramiteIdMaxLength}.");
        if (note is { Length: > NoteMaxLength })
            throw new DomainValidationException($"Note must be ≤{NoteMaxLength}.");

        var requested = DateTime.SpecifyKind(requestedAtUtc, DateTimeKind.Utc);
        return new SubscriptionCancellationRequest
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            StoreSubscriptionId = storeSubscriptionId,
            Kind = kind,
            TramiteId = tramiteId.Trim(),
            RequestedByUserId = requestedByUserId,
            RequestedAt = requested,
            HandledAt = requested,
            HandlingDeadlineAt = requested.Add(HandlingSla),
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            MpPreapprovalId = string.IsNullOrWhiteSpace(mpPreapprovalId) ? null : mpPreapprovalId.Trim(),
        };
    }
}
