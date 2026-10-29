namespace ArggonStores.Domain.Tenancy;

/// <summary>
/// Per-scope tenant source (ADR-0008 / #1006 S1). Set via disposable
/// <see cref="RunAs"/> / <see cref="RunAsPlatform"/> overrides that restore the
/// previous state on <see cref="IDisposable.Dispose"/>. Reading
/// <see cref="StoreId"/> while no store tenant is set throws (fail closed).
/// Switching to a different store while one is already set throws.
/// </summary>
public interface ITenantContext
{
    /// <summary>True while a store override is active; false in platform mode or when unset.</summary>
    bool HasStore { get; }

    /// <summary>True while a platform override is active.</summary>
    bool IsPlatform { get; }

    /// <summary>
    /// Current store id. Throws <see cref="InvalidOperationException"/> when
    /// <see cref="HasStore"/> is false (including platform mode and the unset default).
    /// </summary>
    Guid StoreId { get; }

    /// <summary>
    /// Enter a store tenant override for this scope. Restores the previous state on dispose.
    /// Throws if a different store is already set. Same-store re-entry is allowed.
    /// Audited at Debug (request paths) — prefer disposing at the end of the ambient scope
    /// (e.g. <c>HttpContext.Response.RegisterForDispose</c>) or a <c>using</c> for temporary elevation.
    /// </summary>
    IDisposable RunAs(Guid storeId, string reason);

    /// <summary>
    /// Enter a platform-wide override (no store). Restores the previous state on dispose.
    /// Audited at Information. Does not make <see cref="StoreId"/> readable.
    /// Call sites must stay on the architecture-test allowlist.
    /// </summary>
    IDisposable RunAsPlatform(string reason);
}
