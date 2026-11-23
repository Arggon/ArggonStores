using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Billing.Constancia;







public static class ConstanciaArt10TerEmailGate
{
    public const string BlockReasonMissingDecisionTimestamps = "missing-decided-or-effective-at";
    public const string BlockReasonArrepentimientoDecisionPending = "arrepentimiento-decision-pending";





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
