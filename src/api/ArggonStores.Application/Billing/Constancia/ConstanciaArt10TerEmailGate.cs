using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Legal item 2: art. 10 ter constancia email requires real <see cref="SubscriptionConstancia.DecidedAt"/>
/// / <see cref="SubscriptionConstancia.EffectiveAt"/> (wired by #1181). Call before any
/// <see cref="SubscriptionConstanciaDelivery.MessageTypeConstancia"/> send.
/// </summary>
public static class ConstanciaArt10TerEmailGate
{
    public const string BlockReasonMissingDecisionTimestamps = "missing-decided-or-effective-at";

    /// <summary>
    /// Returns <c>true</c> when decision timestamps are present (UTC, EffectiveAt ≥ DecidedAt).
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

        blockReason = string.Empty;
        return true;
    }
}
