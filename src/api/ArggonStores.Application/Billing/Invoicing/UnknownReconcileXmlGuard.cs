using System.Xml;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Fiscal;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// #974 Reviewer L-c / L3 — safe XML gate for the Unknown reconcile path.
/// Catches non-XML / truncated ARCA bodies without crashing the loop; never logs the raw body.
/// Residual Token/Sign credentials still fail closed (exception propagates).
/// Call site today: domain <c>RecordFeCompConsultar</c> (keeps prior good XML on soft-fail).
/// Worker (task-974-worker) MUST call <see cref="SanitizeOrKeepPrevious"/> before persisting consult XML.
/// </summary>
public static class UnknownReconcileXmlGuard
{
    public readonly record struct Result(
        string? SanitizedXml,
        bool Unparseable,
        bool KeptPrevious,
        PlatformSubscriptionInvoiceAttemptReason? FailureReason);

    /// <summary>
    /// Sanitize for persist. On malformed/DTD/oversized input: returns <paramref name="previousXml"/>
    /// unchanged + <see cref="PlatformSubscriptionInvoiceAttemptReason.WsfeUnparseable"/> and logs without the body.
    /// </summary>
    public static Result SanitizeOrKeepPrevious(
        string? rawBody,
        string? previousXml,
        ILogger logger,
        string context)
    {
        try
        {
            if (!ArcaXmlSanitizer.TrySanitizeForStore(rawBody, out var sanitized))
            {
                logger.LogWarning(
                    "ARCA XML unparseable for {Context}; keeping previous consult XML (raw body not logged)",
                    context);
                return new Result(
                    previousXml,
                    Unparseable: true,
                    KeptPrevious: true,
                    PlatformSubscriptionInvoiceAttemptReason.WsfeUnparseable);
            }

            return new Result(sanitized, Unparseable: false, KeptPrevious: false, FailureReason: null);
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

    /// <summary>Backward-compatible alias; prefers null over previous (prefer <see cref="SanitizeOrKeepPrevious"/>).</summary>
    public static Result SanitizeOrRecordFailure(
        string? rawBody,
        ILogger logger,
        string context)
        => SanitizeOrKeepPrevious(rawBody, previousXml: null, logger, context);
}
