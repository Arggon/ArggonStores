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

    /// <summary>409: subscription state is not eligible for baja / arrepentimiento.</summary>
    public const string NotEligible = "not_eligible";

    /// <summary>409: arrepentimiento 10-day window already closed.</summary>
    public const string WindowClosed = "window_closed";

    /// <summary>502: platform MP upstream / transport fault during cancel.</summary>
    public const string MpUnavailable = "mp_unavailable";

    /// <summary>502: platform MP rejected the cancel (non-transient 4xx).</summary>
    public const string MpRejected = "mp_rejected";

    /// <summary>409: remote preapproval is missing or not bound to this store.</summary>
    public const string MpPreapprovalMismatch = "mp_preapproval_mismatch";

    /// <summary>400: optional note exceeds max length after trim.</summary>
    public const string NoteTooLong = "note_too_long";

    /// <summary>400: kind is not baja or arrepentimiento.</summary>
    public const string InvalidReason = "invalid_reason";
}
