namespace ArggonStores.Shared.Privacy;

public sealed record InternationalTransferConsentConfig
{
    public bool Enabled { get; init; }
    public string Provider { get; init; } = string.Empty;
    public string Country { get; init; } = string.Empty;
    public string TextVersion { get; init; } = string.Empty;
    public string Text { get; init; } = string.Empty;
}

public static class DataTransferConsentErrorCodes
{
    public const string Missing = "DataTransferConsent.Missing";

    public const string Outdated = "DataTransferConsent.Outdated";

    public static bool IsDataTransferConsent(string? code) =>
        code is Missing or Outdated;
}
