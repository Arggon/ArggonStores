namespace ArggonStores.Api.Options;

/// <summary>
/// task-email-billing-config-durable-deploy: a Billing:*EmailDeliveryEnabled=true flag with an
/// unusable email configuration would stop legally-required acuse/constancia mail silently.
/// Program logs one warning naming the missing keys (never their values) after the host is built;
/// this check does NOT fail startup (the existing options validators keep their own fail-closed
/// rules). The durable fix is to set the keys in the <c>arggonstores-prod</c> variable group and
/// deploy: the Aspire AppHost is authoritative for the Container App env.
/// </summary>
public static class EmailDeliveryConfigWarning
{
    public const string ProviderKey = "Email:Provider";
    public const string FromAddressKey = "Email:FromAddress";
    public const string AcsEndpointKey = "Email:Acs:Endpoint";

    /// <summary>
    /// Returns the enabled Billing email flags and the configuration keys they still need, or
    /// <c>null</c> when no flag is on or the configuration is complete and usable.
    /// </summary>
    public static EmailDeliveryConfigGap? Find(IConfiguration configuration)
    {
        var flags = new List<string>(2);
        if (configuration.GetValue("Billing:AcuseEmailDeliveryEnabled", false))
        {
            flags.Add("Billing:AcuseEmailDeliveryEnabled");
        }

        if (configuration.GetValue("Billing:ConstanciaEmailDeliveryEnabled", false))
        {
            flags.Add("Billing:ConstanciaEmailDeliveryEnabled");
        }

        if (flags.Count == 0)
        {
            return null;
        }

        var missing = new List<string>(3);
        var provider = configuration[ProviderKey]?.Trim();
        var providerUsable = !string.IsNullOrEmpty(provider)
            && !string.Equals(provider, "Off", StringComparison.OrdinalIgnoreCase);
        if (!providerUsable)
        {
            // Off/empty means NoOpEmailSender: every send is dropped.
            missing.Add(ProviderKey);
        }

        if (string.IsNullOrWhiteSpace(configuration[FromAddressKey]))
        {
            missing.Add(FromAddressKey);
        }

        if (string.Equals(provider, "Acs", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(configuration[AcsEndpointKey]))
        {
            missing.Add(AcsEndpointKey);
        }

        return missing.Count == 0 ? null : new EmailDeliveryConfigGap(flags, missing);
    }
}

/// <summary>Enabled Billing email flags plus the configuration keys that are still missing.</summary>
public sealed record EmailDeliveryConfigGap(
    IReadOnlyList<string> EnabledFlags,
    IReadOnlyList<string> MissingKeys);
