namespace ArggonStores.Domain.Enums;

/// <summary>
/// Per-store operational purge episode state (#1003a / design-1003 §5.1).
/// </summary>
public enum OperationalPurgeStatus
{
    Pending = 0,
    Archiving = 1,
    Archived = 2,
    Purging = 3,
    Purged = 4,
    Failed = 5,
}
