using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;





public sealed class StoreLegalHoldEvent
{
    private StoreLegalHoldEvent()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public LegalHoldAction Action { get; private set; }
    public LegalHoldReasonCode? ReasonCode { get; private set; }

    public string? ClearReason { get; private set; }
    public Guid Actor { get; private set; }
    public DateTime At { get; private set; }

    public static StoreLegalHoldEvent ForSet(
        Guid storeId,
        LegalHoldReasonCode reasonCode,
        Guid actor,
        DateTime atUtc)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("StoreId is required.");
        if (actor == Guid.Empty)
            throw new DomainValidationException("Actor is required.");

        return new StoreLegalHoldEvent
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            Action = LegalHoldAction.Set,
            ReasonCode = reasonCode,
            ClearReason = null,
            Actor = actor,
            At = DateTime.SpecifyKind(atUtc, DateTimeKind.Utc),
        };
    }

    public static StoreLegalHoldEvent ForCleared(
        Guid storeId,
        Guid actor,
        string clearReason,
        LegalHoldReasonCode? priorReasonCode,
        DateTime atUtc)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("StoreId is required.");
        if (actor == Guid.Empty)
            throw new DomainValidationException("Actor is required.");
        if (string.IsNullOrWhiteSpace(clearReason))
            throw new DomainValidationException("ClearReason is required.");
        if (clearReason.Length > 128)
            throw new DomainValidationException("ClearReason must be at most 128 characters.");

        return new StoreLegalHoldEvent
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            Action = LegalHoldAction.Cleared,
            ReasonCode = priorReasonCode,
            ClearReason = clearReason.Trim(),
            Actor = actor,
            At = DateTime.SpecifyKind(atUtc, DateTimeKind.Utc),
        };
    }
}
