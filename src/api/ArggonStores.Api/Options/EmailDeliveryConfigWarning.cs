namespace ArggonStores.Api.Options;

public static class EmailDeliveryConfigWarning
{
    public const string ProviderKey = "Email:Provider";
    public const string FromAddressKey = "Email:FromAddress";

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

        var missing = new List<string>(2);
        var provider = configuration[ProviderKey]?.Trim();
        var providerUsable = !string.IsNullOrEmpty(provider)
            && !string.Equals(provider, "Off", StringComparison.OrdinalIgnoreCase);
        if (!providerUsable)
        {
            missing.Add(ProviderKey);
        }

        if (string.IsNullOrWhiteSpace(configuration[FromAddressKey]))
        {
            missing.Add(FromAddressKey);
        }

        return missing.Count == 0 ? null : new EmailDeliveryConfigGap(flags, missing);
    }
}

public sealed record EmailDeliveryConfigGap(
    IReadOnlyList<string> EnabledFlags,
    IReadOnlyList<string> MissingKeys);
