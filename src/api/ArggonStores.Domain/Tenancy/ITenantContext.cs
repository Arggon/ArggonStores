namespace ArggonStores.Domain.Tenancy;

/// <summary>
/// Per-scope tenant source (ADR-0008 / #1006 S1). Set once per request or background
/// scope via <see cref="RunAs"/> or <see cref="RunAsPlatform"/>. Reading
/// <see cref="StoreId"/> while no store tenant is set throws (fail closed).
/// </summary>
public interface ITenantContext
{
    /// <summary>True after <see cref="RunAs"/>; false after <see cref="RunAsPlatform"/> or when unset.</summary>
    bool HasStore { get; }

    /// <summary>True after <see cref="RunAsPlatform"/>.</summary>
    bool IsPlatform { get; }

    /// <summary>
    /// Current store id. Throws <see cref="InvalidOperationException"/> when
    /// <see cref="HasStore"/> is false (including platform mode and the unset default).
    /// </summary>
    Guid StoreId { get; }

    /// <summary>Set the store tenant for this scope. Clears platform mode. Audited.</summary>
    void RunAs(Guid storeId, string reason);

    /// <summary>
    /// Mark this scope as platform-wide (no store). Clears any store. Audited.
    /// Cross-tenant sweeps and design-time paths use this; it does not make
    /// <see cref="StoreId"/> readable.
    /// </summary>
    void RunAsPlatform(string reason);
}
