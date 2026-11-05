using System.Xml;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Fiscal;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// #974 Reviewer L-c / L3 — safe XML gate for the Unknown reconcile path.
/// Catches non-XML / truncated ARCA bodies without crashing the loop; never logs the raw body.
/// Residual Token/Sign credentials still fail closed (exception propagates).
/// The reconcile worker (task-974-worker) MUST record every FECompConsultar response through
/// <see cref="RecordConsult(PlatformSubscriptionInvoice, string?, ILogger, DateTime)"/> /
/// <see cref="RecordConsult(PlatformSubscriptionCreditNote, string?, ILogger, DateTime)"/>, which run
/// <see cref="SanitizeOrKeepPrevious"/> with the entity's current XML (#1186).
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

    /// <summary>
    /// Worker entry point for an invoice FECompConsultar response (#1186): sanitizes through
    /// <see cref="SanitizeOrKeepPrevious"/> with the invoice's current <c>LastConsultResponseXml</c>,
    /// then records the consult. Malformed/DTD/PI input keeps the previous XML and returns
    /// <see cref="PlatformSubscriptionInvoiceAttemptReason.WsfeUnparseable"/>.
    /// </summary>
    public static Result RecordConsult(
        PlatformSubscriptionInvoice invoice,
        string? rawBody,
        ILogger logger,
        DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var result = SanitizeOrKeepPrevious(rawBody, invoice.LastConsultResponseXml, logger, $"invoice:{invoice.Id}");
        invoice.RecordFeCompConsultar(result.SanitizedXml, utcNow);
        return result;
    }

    /// <summary>Credit-note counterpart of <see cref="RecordConsult(PlatformSubscriptionInvoice, string?, ILogger, DateTime)"/>.</summary>
    public static Result RecordConsult(
        PlatformSubscriptionCreditNote creditNote,
        string? rawBody,
        ILogger logger,
        DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(creditNote);
        var result = SanitizeOrKeepPrevious(rawBody, creditNote.LastConsultResponseXml, logger, $"credit-note:{creditNote.Id}");
        creditNote.RecordFeCompConsultar(result.SanitizedXml, utcNow);
        return result;
    }
}
