using ArggonStores.Application.Common;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Infrastructure.Data;

/// <summary>
/// Configuration-bound <see cref="ITaxPolicy"/> (task-flag-disable-taxes): reads
/// <c>Features:Taxes:Enabled</c> (default true — taxes on unless explicitly
/// disabled). The key is injected by the AppHost into the API as
/// <c>Features__Taxes__Enabled</c> so an operator flips the kill-switch with one
/// environment variable; the value is read live, like the Blazor-side
/// <c>FeatureFlags</c>, so an env-var change picked up by a config reload applies
/// without code paths drifting apart.
/// </summary>
public class ConfiguredTaxPolicy : ITaxPolicy
{
    private readonly IConfiguration _configuration;

    public ConfiguredTaxPolicy(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public bool TaxesEnabled =>
        _configuration.GetValue<bool?>("Features:Taxes:Enabled") ?? true;
}
