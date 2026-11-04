using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Legal item 2 / item 1: art. 10 ter constancia email requires a recorded decision
/// (<see cref="SubscriptionConstancia.DecidedAt"/> / <see cref="SubscriptionConstancia.EffectiveAt"/>).
/// Call before any <see cref="SubscriptionConstanciaDelivery.MessageTypeConstancia"/> send.
/// </summary>
public static class ConstanciaArt10TerEmailGate
{
    public const string BlockReasonMissingDecisionTimestamps = "missing-decided-or-effective-at";
    public const string BlockReasonArrepentimientoDecisionPending = "arrepentimiento-decision-pending";

    /// <summary>
    /// Returns <c>true</c> when decision timestamps are present (UTC, EffectiveAt ≥ DecidedAt)
    /// and arrepentimiento is not still awaiting a refund decision.
    /// </summary>
    public static bool IsReady(SubscriptionConstancia constancia, out string blockReason)
    {
        ArgumentNullException.ThrowIfNull(constancia);
        if (constancia.DecidedAt == default || constancia.EffectiveAt == default)
        {
            blockReason = BlockReasonMissingDecisionTimestamps;
            return false;
        }

        if (constancia.EffectiveAt < constancia.DecidedAt)
        {
            blockReason = BlockReasonMissingDecisionTimestamps;
            return false;
        }

        // Legal item 1: arrepentimiento created while RefundPending has no refund decision yet.
        // #1181 keeps DecidedAt NOT NULL + insert-fill to RequestedAt, so cancel-time rows land with
        // DecidedAt == RequestedAt. Treat that as "decision pending" until a post-refund path
        // records a distinct DecidedAt (schema nullability is a follow-up vs #1181).
        if (string.Equals(constancia.Kind, SubscriptionCancelReasons.Arrepentimiento, StringComparison.Ordinal)
            && constancia.DecidedAt == constancia.RequestedAt)
        {
            blockReason = BlockReasonArrepentimientoDecisionPending;
            return false;
        }

        blockReason = string.Empty;
        return true;
    }
}
