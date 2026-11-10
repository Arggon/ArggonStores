using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Receptor;

/// <summary>
/// Where the receptor condition IDs come from (Designer SPEC §4 "Options source").
/// <para>
/// <b>Seam for task-974-rece-wsfe-adapter:</b> when the ARCA adapter exists it registers an
/// implementation that calls <c>FEParamGetCondicionIvaReceptor(ClaseCmp="C")</c> for the active
/// issuer, maps each returned <c>Id</c> to a <see cref="Shared.Billing.ReceptorDocRules"/> key,
/// caches the last good answer (<see cref="ReceptorConditionSourceResult.Source"/> = "cache" when
/// serving it after a failed call) and returns <see cref="ReceptorConditionSourceResult.Unavailable"/>
/// when no answer and no cache exist (→ 503). Until then <see cref="ConfigSeedReceptorConditionSource"/>
/// serves the contador-signed seed (empty by default → fail-closed).
/// </para>
/// </summary>
public interface IReceptorConditionSource
{
    Task<ReceptorConditionSourceResult> GetConditionsAsync(CancellationToken cancellationToken = default);
}

/// <summary>One condition as the source reports it (key already mapped; ID stays server-side).</summary>
public sealed record ReceptorConditionSourceEntry(string Key, int CondicionIvaReceptorId, string? Label);

public sealed record ReceptorConditionSourceResult(
    bool Available,
    string Source,
    IReadOnlyList<ReceptorConditionSourceEntry> Entries)
{
    public static ReceptorConditionSourceResult Unavailable { get; } =
        new(false, "none", Array.Empty<ReceptorConditionSourceEntry>());
}

/// <summary>Serves <c>Billing:Receptor:ConditionSeed</c>. An empty seed yields an empty list, never a fallback.</summary>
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
