using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Legal item 2 / item 1: art. 10 ter constancia email requires a recorded decision
/// (<see cref="SubscriptionConstancia.DecidedAt"/> / <see cref="SubscriptionConstancia.EffectiveAt"/>)
/// and a resolved refund status (<see cref="IsRefundDecided"/>).
/// Call before any <see cref="SubscriptionConstanciaDelivery.MessageTypeConstancia"/> send.
/// </summary>
public static class ConstanciaArt10TerEmailGate
{
    public const string BlockReasonMissingDecisionTimestamps = "missing-decided-or-effective-at";
    public const string BlockReasonArrepentimientoDecisionPending = "arrepentimiento-decision-pending";

    /// <summary>
    /// True once refund status is no longer <c>RefundPending</c>; always true for baja.
    /// Derived from refund status only — never from stored DecidedAt/EffectiveAt.
    /// </summary>
    public static bool IsRefundDecided(string kind, IReadOnlyList<SubscriptionCharge> approvedCharges)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(approvedCharges);
        if (string.Equals(kind, SubscriptionCancelReasons.Baja, StringComparison.Ordinal))
            return true;
        for (var i = 0; i < approvedCharges.Count; i++)
        {
            if (approvedCharges[i].RefundPending)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Returns <c>true</c> when the refund decision is settled and decision timestamps are present
    /// (UTC, EffectiveAt ≥ DecidedAt). Refund readiness is taken from <paramref name="isRefundDecided"/>,
    /// never from comparing DecidedAt to RequestedAt.
    /// </summary>
    /// <summary>
    /// Preferred send-time gate: recompute refund-decided from the live approved-charge ledger
    /// (Architect L4 / Security P3) — never a value frozen at cancel.
    /// </summary>
    public static bool IsReady(
        SubscriptionConstancia constancia,
        IReadOnlyList<SubscriptionCharge> approvedCharges,
        out string blockReason) =>
        IsReady(constancia, IsRefundDecided(constancia.Kind, approvedCharges), out blockReason);

    public static bool IsReady(SubscriptionConstancia constancia, bool isRefundDecided, out string blockReason)
    {
        ArgumentNullException.ThrowIfNull(constancia);
        if (!isRefundDecided)
        {
            blockReason = BlockReasonArrepentimientoDecisionPending;
            return false;
        }

        // #1184 blocker 7: pending constancias store NULL (never a request-time placeholder).
        // Keep the MinValue sentinel guard too: a legacy/rolled-back row with the old Down default
        // (0001-01-01) must not pass as a real decision.
        var decidedAt = constancia.DecidedAt;
        var effectiveAt = constancia.EffectiveAt;
        if (decidedAt is null || decidedAt.Value == default
            || effectiveAt is null || effectiveAt.Value == default)
        {
            blockReason = BlockReasonMissingDecisionTimestamps;
            return false;
        }

        if (effectiveAt.Value < decidedAt.Value)
        {
            blockReason = BlockReasonMissingDecisionTimestamps;
            return false;
        }

        blockReason = string.Empty;
        return true;
    }
}
