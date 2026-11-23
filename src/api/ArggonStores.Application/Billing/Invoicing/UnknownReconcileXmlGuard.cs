using System.Xml;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Fiscal;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Billing.Invoicing;










public static class UnknownReconcileXmlGuard
{
    public readonly record struct Result(
        string? SanitizedXml,
        bool Unparseable,
        bool KeptPrevious,
        PlatformSubscriptionInvoiceAttemptReason? FailureReason);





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

            logger.LogError(
                ex,
                "ARCA XML sanitize failed closed for {Context} (raw body not logged)",
                context);
            throw;
        }
    }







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
