using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>Reviewer L2: archive rows must not expire early and source must precede archive.</summary>
internal static class FiscalArchiveGuards
{
    public static void ValidateTiming(DateOnly fiscalYearEnd, DateOnly retainUntil, DateTime sourceCreatedAt, DateTime archivedAtUtc)
    {
        if (retainUntil < fiscalYearEnd)
            throw new DomainValidationException("RetainUntil must be on or after FiscalYearEnd.");
        var archived = DateTime.SpecifyKind(archivedAtUtc, DateTimeKind.Utc);
        var source = DateTime.SpecifyKind(sourceCreatedAt, DateTimeKind.Utc);
        if (source > archived)
            throw new DomainValidationException("SourceCreatedAt must be on or before ArchivedAt.");
    }
}
