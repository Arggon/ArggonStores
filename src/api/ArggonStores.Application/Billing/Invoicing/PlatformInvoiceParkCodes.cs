namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// #1266 ops resolution (<c>task-1266-needsreceptor-out-of-window-ops</c>): classifies a
/// <c>NeedsReceptor</c> park code as store-fixable (data) or ops-owned (non-data).
/// <para>
/// <b>Data park</b> = <c>RECEIVER_CUIT_MISSING</c>: the store saves a complete receptor profile and
/// the existing promotion path re-queues the hook, so the PlatformAdmin resolution action refuses
/// it (a store-owned fix must not be closed or re-dated by ops).
/// </para>
/// <para>
/// <b>Ops park</b> = every other code (today <c>OUTSIDE_CBTEFCH_WINDOW</c>, including the 10016
/// last-authorized resolve). Unknown/legacy codes default to ops-owned: they have no product path
/// out of Status 3 and must be visible and resolvable rather than silently stuck.
/// </para>
/// </summary>
public static class PlatformInvoiceParkCodes
{
    public const string DataKind = "data";
    public const string OpsKind = "ops";

    /// <summary>True when the park is fixable by the store itself (receptor data).</summary>
    public static bool IsDataPark(string? code) =>
        string.Equals(code, PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, StringComparison.Ordinal);

    /// <summary><see cref="DataKind"/> for receptor-data parks, <see cref="OpsKind"/> otherwise.</summary>
    public static string KindOf(string? code) => IsDataPark(code) ? DataKind : OpsKind;
}
