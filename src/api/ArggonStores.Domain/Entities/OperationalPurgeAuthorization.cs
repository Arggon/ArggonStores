using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;









public sealed class OperationalPurgeAuthorization : ITenantScoped
{
    public const int DefaultValidityHours = 24;

    private OperationalPurgeAuthorization()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }

    public Guid ApprovedBy { get; private set; }
    public DateTime ApprovedAt { get; private set; }

    public DateTime ExpiresAt { get; private set; }

    public string Reason { get; private set; } = string.Empty;
    public DateTime? ConsumedAt { get; private set; }

    public Guid? RunId { get; private set; }

    public bool IsAvailable(DateTime nowUtc) =>
        ConsumedAt is null && ExpiresAt > DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);




    public static OperationalPurgeAuthorization Create(
        Guid storeId,
        Guid approvedBy,
        DateTime approvedAtUtc,
        string reason)
    {
        if (storeId == Guid.Empty || approvedBy == Guid.Empty)
            throw new DomainValidationException("StoreId and ApprovedBy are required.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 128)
            throw new DomainValidationException("Reason is required and must be ≤128 chars.");
        var approved = DateTime.SpecifyKind(approvedAtUtc, DateTimeKind.Utc);
        var expires = approved.AddHours(DefaultValidityHours);

        return new OperationalPurgeAuthorization
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            ApprovedBy = approvedBy,
            ApprovedAt = approved,
            ExpiresAt = expires,
            Reason = reason.Trim(),
        };
    }


    public static OperationalPurgeAuthorization CreateForTestsOrOutOfBand(
        Guid storeId,
        Guid approvedBy,
        DateTime approvedAtUtc,
        string reason) =>
        Create(storeId, approvedBy, approvedAtUtc, reason);

    public void Consume(Guid runId, DateTime nowUtc)
    {
        if (ConsumedAt is not null)
            throw new DomainValidationException("Authorization already consumed.");
        if (ExpiresAt <= DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc))
            throw new DomainValidationException("Authorization expired.");
        if (runId == Guid.Empty)
            throw new DomainValidationException("RunId is required.");
        ConsumedAt = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        RunId = runId;
    }
}
