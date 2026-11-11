namespace ArggonStores.Application.Email;

/// <summary>Outcome of an <see cref="IEmailSender.SendAsync"/> call.</summary>
public sealed class EmailSendResult
{
    public bool Succeeded { get; init; }

    /// <summary>
    /// True when the provider returned an ambiguous outcome (timeout, unknown status).
    /// Callers must record Unknown and must not re-send under the same idempotency key.
    /// </summary>
    public bool Ambiguous { get; init; }

    public string? ProviderMessageId { get; init; }
    public string? Error { get; init; }

    public static EmailSendResult Ok(string? providerMessageId = null) =>
        new() { Succeeded = true, ProviderMessageId = providerMessageId };

    public static EmailSendResult Fail(string error) =>
        new() { Succeeded = false, Error = error };

    public static EmailSendResult Unknown(string? providerMessageId = null, string? error = null) =>
        new() { Succeeded = false, Ambiguous = true, ProviderMessageId = providerMessageId, Error = error };
}
