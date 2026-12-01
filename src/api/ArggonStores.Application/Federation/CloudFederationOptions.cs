namespace ArggonStores.Application.Federation;

public sealed class CloudFederationOptions
{
    public const string SectionName = "CloudFederation";

    public bool? Enabled { get; set; }

    public string Endpoint { get; set; } = "https://api.arggonstores.com";

    public string PublicStorefrontUrl { get; set; } = string.Empty;

    public int SyncIntervalMinutes { get; set; } = 15;

    public int ActiveHeartbeatWindowHours { get; set; } = 72;

    public bool AllowPrivateNetworkUrls { get; set; }
}
