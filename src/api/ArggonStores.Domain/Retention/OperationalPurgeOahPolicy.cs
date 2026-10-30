namespace ArggonStores.Domain.Retention;

/// <summary>
/// Legal ruling 2026-10-30 (PR #1087): <b>KEEP</b> OrderAttentionHistory in the 90-day
/// operational purge. Isolated so a future ruling can flip with a small change.
/// </summary>
/// <remarks>
/// <para>
/// <b>Active variant (a) KEEP:</b> OAH rows are never deleted by the 90-day job.
/// EcommerceOrders that still have OAH rows (FK Restrict) are also retained, along with
/// their Cascade children (items, payment transactions). Retained orders inherit
/// RetainUntil = FiscalYearEnd + FiscalArchiveYears; a later long-retention purge that
/// reuses the same gates is <b>deferred</b> (not built in 1003b).
/// </para>
/// <para>
/// <b>Variant (b) PURGE — not active.</b> Schema needs for a flip:
/// (1) migrator-owned SECURITY DEFINER function that DELETEs OAH for one StoreId and
/// writes an append-only purge-step audit (row triggers block plain DELETE even for owner);
/// (2) REVOKE EXECUTE FROM PUBLIC; GRANT only to the purge job connection / role — never
/// GRANT DELETE on OrderAttentionHistory to arggon_app;
/// (3) put <c>OrderAttentionHistory</c> back in DeleteOrder
/// and remove the "orders with OAH" retention filter in the repository.
/// Expand-only for (a)→keep-as-is: no DDL. For (b): new function + grants migration only.
/// </para>
/// <para>
/// OAH columns today: StoreId, OrderId, Event, Reason (enum), ProviderPaymentId, CreatedAt,
/// ResolvedBy (staff Guid). No free-text consumer PII. ProviderPaymentId is an operational
/// MP reference — redaction/pseudonymization deferred if Legal later requires it.
/// </para>
/// </remarks>
public static class OperationalPurgeOahPolicy
{
    /// <summary>Legal KEEP (a). Set false only together with variant (b) schema + DeleteOrder change.</summary>
    public const bool KeepOrderAttentionHistory = true;

    /// <summary>DeleteOrder key that must stay absent while KeepOrderAttentionHistory is true.</summary>
    public const string OrderAttentionHistoryTableKey = "OrderAttentionHistory";
}
