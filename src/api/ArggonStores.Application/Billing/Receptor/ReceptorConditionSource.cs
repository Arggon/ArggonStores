using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Receptor;













public interface IReceptorConditionSource
{
    Task<ReceptorConditionSourceResult> GetConditionsAsync(CancellationToken cancellationToken = default);
}


public sealed record ReceptorConditionSourceEntry(string Key, int CondicionIvaReceptorId, string? Label);

public sealed record ReceptorConditionSourceResult(
    bool Available,
    string Source,
    IReadOnlyList<ReceptorConditionSourceEntry> Entries)
{
    public static ReceptorConditionSourceResult Unavailable { get; } =
        new(false, "none", Array.Empty<ReceptorConditionSourceEntry>());
}


public sealed class ConfigSeedReceptorConditionSource : IReceptorConditionSource
{
    public const string SourceName = "seed";

    private readonly IOptionsMonitor<BillingReceptorOptions> _options;

    public ConfigSeedReceptorConditionSource(IOptionsMonitor<BillingReceptorOptions> options) =>
        _options = options;

    public Task<ReceptorConditionSourceResult> GetConditionsAsync(CancellationToken cancellationToken = default)
    {
        var entries = _options.CurrentValue.ConditionSeed
            .Where(e => e is not null && !string.IsNullOrWhiteSpace(e.Key) && e.CondicionIvaReceptorId > 0)
            .Select(e => new ReceptorConditionSourceEntry(e.Key.Trim(), e.CondicionIvaReceptorId, e.Label))
            .ToList();
        return Task.FromResult(new ReceptorConditionSourceResult(true, SourceName, entries));
    }
}
