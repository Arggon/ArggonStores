using System.Xml;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Fiscal;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// #974 Reviewer L-c — safe XML gate for the Unknown reconcile worker loop.
/// Catches non-XML / truncated ARCA bodies without crashing the loop; never logs the raw body.
/// Residual Token/Sign credentials still fail closed (exception propagates).
/// </summary>
public static class UnknownReconcileXmlGuard
{
    public readonly record struct Result(
        string? SanitizedXml,
        bool Unparseable,
        PlatformSubscriptionInvoiceAttemptReason? FailureReason);

    /// <summary>
    /// Sanitize for persist. On malformed/DTD/oversized input: returns null XML +
    /// <see cref="PlatformSubscriptionInvoiceAttemptReason.WsfeUnparseable"/> and logs without the body.
    /// </summary>
    public static Result SanitizeOrRecordFailure(
        string? rawBody,
        ILogger logger,
        string context)
    {
        try
        {
            if (!ArcaXmlSanitizer.TrySanitizeForStore(rawBody, out var sanitized))
            {
                logger.LogWarning(
                    "ARCA XML unparseable for {Context}; storing null and continuing (raw body not logged)",
                    context);
                return new Result(null, Unparseable: true, PlatformSubscriptionInvoiceAttemptReason.WsfeUnparseable);
            }

            return new Result(sanitized, Unparseable: false, FailureReason: null);
        }
        catch (XmlException ex)
        {
            // Residual Token/Sign (or other fail-closed sanitize errors) — do not swallow.
            logger.LogError(
                ex,
                "ARCA XML sanitize failed closed for {Context} (raw body not logged)",
                context);
            throw;
        }
    }
}
