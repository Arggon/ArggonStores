using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Reviewer L2 / Legal L6: archive rows must not expire early; RetainUntil = FiscalYearEnd + N years
/// (default N=10 via Retention:FiscalArchiveYears). Source must precede archive.
/// </summary>
public static class FiscalArchiveGuards
{
    public static DateOnly ComputeRetainUntil(DateOnly fiscalYearEnd, int fiscalArchiveYears)
    {
        if (fiscalArchiveYears < 1)
            throw new DomainValidationException("FiscalArchiveYears must be at least 1.");
        return fiscalYearEnd.AddYears(fiscalArchiveYears);
    }

    public static void ValidateTiming(DateOnly fiscalYearEnd, DateOnly retainUntil, DateTime sourceCreatedAt, DateTime archivedAtUtc)
    {
        if (retainUntil < fiscalYearEnd)
            throw new DomainValidationException("RetainUntil must be on or after FiscalYearEnd.");
        var archived = DateTime.SpecifyKind(archivedAtUtc, DateTimeKind.Utc);
        var source = DateTime.SpecifyKind(sourceCreatedAt, DateTimeKind.Utc);
        if (source > archived)
            throw new DomainValidationException("SourceCreatedAt must be on or before ArchivedAt.");
    }

    /// <summary>Assert RetainUntil equals FiscalYearEnd + years (Legal MUST for 1003b archiver).</summary>
    public static void ValidateRetainUntilFormula(DateOnly fiscalYearEnd, DateOnly retainUntil, int fiscalArchiveYears)
    {
        var expected = ComputeRetainUntil(fiscalYearEnd, fiscalArchiveYears);
        if (retainUntil != expected)
            throw new DomainValidationException(
                $"RetainUntil must equal FiscalYearEnd + {fiscalArchiveYears} years ({expected:yyyy-MM-dd}).");
        if (retainUntil < fiscalYearEnd)
            throw new DomainValidationException("RetainUntil must be on or after FiscalYearEnd.");
    }
}
