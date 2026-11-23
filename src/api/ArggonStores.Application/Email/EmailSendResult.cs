namespace ArggonStores.Application.Email;


public sealed class EmailSendResult
{
    public bool Succeeded { get; init; }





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
