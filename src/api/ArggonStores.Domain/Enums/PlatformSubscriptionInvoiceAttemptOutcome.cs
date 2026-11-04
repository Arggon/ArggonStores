namespace ArggonStores.Domain.Enums;

/// <summary>#974 M1 audit outcomes for a Factura C issue / consult attempt.</summary>
public enum PlatformSubscriptionInvoiceAttemptOutcome
{
    /// <summary>WSFE timeout / ambiguous — invoice entered Unknown with CbteNro reserved.</summary>
    EnteredUnknown = 0,
    /// <summary>FECompConsultar failed or could not confirm — stay Unknown; retry consult only.</summary>
    ConsultFailed = 1,
    /// <summary>Consult confirmed ARCA never received N — release CbteNro, Rejected, re-issue next.</summary>
    NeverReceivedReleased = 2,
    /// <summary>Consult showed N authorized — adopt CAE via mark_authorized; do not re-issue.</summary>
    AuthorizedAdopted = 3,
    /// <summary>Clear ARCA result R on Requesting — release CbteNro (gap-free A5).</summary>
    RejectedClearR = 4,
}
