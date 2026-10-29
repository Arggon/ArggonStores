namespace ArggonStores.Application.Email;

/// <summary>Outcome of an <see cref="IEmailSender.SendAsync"/> call.</summary>
public sealed class EmailSendResult
{
    public bool Succeeded { get; init; }
    public string? ProviderMessageId { get; init; }
    public string? Error { get; init; }

    public static EmailSendResult Ok(string? providerMessageId = null) =>
        new() { Succeeded = true, ProviderMessageId = providerMessageId };

    public static EmailSendResult Fail(string error) =>
        new() { Succeeded = false, Error = error };
}
