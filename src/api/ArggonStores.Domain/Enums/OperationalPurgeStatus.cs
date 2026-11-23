namespace ArggonStores.Domain.Enums;




public enum OperationalPurgeStatus
{
    Pending = 0,
    Archiving = 1,
    Archived = 2,
    Purging = 3,
    Purged = 4,
    Failed = 5,
}
