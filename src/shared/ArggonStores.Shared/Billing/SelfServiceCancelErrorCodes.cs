namespace ArggonStores.Shared.Billing;

/// <summary>
/// ProblemDetails <c>code</c> values for #745 self-service baja / arrepentimiento.
/// Kept in Shared so Web never embeds Material Symbols-colliding literals like
/// <c>window_closed</c> (IconFontSubsetTest scans Web string literals).
/// </summary>
public static class SelfServiceCancelErrorCodes
{
    /// <summary>ProblemDetails extension key carrying the machine-readable error code.</summary>
    public const string CodeKey = "code";

    /// <summary>409: subscription state is not eligible for baja.</summary>
    public const string NotEligible = "not_eligible";

    /// <summary>409: arrepentimiento 10-day window already closed.</summary>
    public const string WindowClosed = "window_closed";
}
