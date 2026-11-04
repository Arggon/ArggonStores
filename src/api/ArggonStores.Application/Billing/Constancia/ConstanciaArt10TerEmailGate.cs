using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Legal item 2: art. 10 ter constancia email stays blocked until #1181 lands real
/// <c>DecidedAt</c> / <c>EffectiveAt</c> (not RequestedAt copies). Call before any
/// <see cref="SubscriptionConstanciaDelivery.MessageTypeConstancia"/> send.
/// </summary>
public static class ConstanciaArt10TerEmailGate
{
    public const string BlockReasonAwaiting1181 = "awaiting-1181-real-decided-effective-at";

    /// <summary>
    /// Returns <c>false</c> until post-#1181 wiring can verify real decision timestamps.
    /// </summary>
    public static bool IsReady(SubscriptionConstancia constancia, out string blockReason)
    {
        ArgumentNullException.ThrowIfNull(constancia);
        // TODO(#1181): after DecidedAt/EffectiveAt exist on the entity, require them to be
        // the counsel-populated values (not RequestedAt defaults) before allowing send.
        blockReason = BlockReasonAwaiting1181;
        return false;
    }
}
