namespace ArggonStores.Domain.Enums;

/// <summary>
/// Why a store is under legal hold (blocks #1003 purge). Codes only — no free-text PII.
/// Source of truth: <see cref="Entities.Store.LegalHold"/>.
/// </summary>
public enum LegalHoldReasonCode
{
    Unspecified = 0,
    Litigation = 1,
    RegulatoryRequest = 2,
    InternalInvestigation = 3,
    ContadorHold = 4,
}
