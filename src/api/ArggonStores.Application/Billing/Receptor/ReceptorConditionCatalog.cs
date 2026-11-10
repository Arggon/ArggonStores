using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Receptor;

/// <summary>A condition the platform may use on a Factura C, with its ARCA ID resolved.</summary>
public sealed record ReceptorConditionOption(
    string Key,
    string Label,
    int DocTipo,
    int CondicionIvaReceptorId);

public sealed record ReceptorConditionCatalogResult(
    bool Available,
    string Source,
    IReadOnlyList<ReceptorConditionOption> Options)
{
    public ReceptorConditionOption? Find(string? key) =>
        key is null ? null : Options.FirstOrDefault(o => string.Equals(o.Key, key, StringComparison.Ordinal));
}

/// <summary>
/// Source ∩ allowlist, mapped through <see cref="ReceptorDocRules"/> (the single mapping class).
/// Keys the mapping class does not know (e.g. "IVA No Responsable", "Sujeto No Categorizado")
/// are dropped even if the source returns them (AC-23).
/// </summary>
public interface IReceptorConditionCatalog
{
    Task<ReceptorConditionCatalogResult> GetAsync(CancellationToken cancellationToken = default);
}

public sealed class ReceptorConditionCatalog : IReceptorConditionCatalog
{
    private readonly IReceptorConditionSource _source;
    private readonly IOptionsMonitor<BillingReceptorOptions> _options;

    public ReceptorConditionCatalog(
        IReceptorConditionSource source,
        IOptionsMonitor<BillingReceptorOptions> options)
    {
        _source = source;
        _options = options;
    }

    public async Task<ReceptorConditionCatalogResult> GetAsync(CancellationToken cancellationToken = default)
    {
        var raw = await _source.GetConditionsAsync(cancellationToken);
        if (!raw.Available)
            return new ReceptorConditionCatalogResult(false, raw.Source, Array.Empty<ReceptorConditionOption>());

        return new ReceptorConditionCatalogResult(true, raw.Source, Build(raw.Entries, _options.CurrentValue));
    }

    internal static IReadOnlyList<ReceptorConditionOption> Build(
        IReadOnlyList<ReceptorConditionSourceEntry> entries,
        BillingReceptorOptions options)
    {
        var result = new List<ReceptorConditionOption>();
        foreach (var key in options.EffectiveSupportedConditions.Distinct(StringComparer.Ordinal))
        {
            if (!ReceptorDocRules.IsKnownKey(key))
                continue;
            // First entry per key wins; an ambiguous duplicate is a config error caught at startup.
            var entry = entries.FirstOrDefault(e => string.Equals(e.Key, key, StringComparison.Ordinal));
            if (entry is null || entry.CondicionIvaReceptorId <= 0)
                continue;
            var docTipo = ReceptorDocRules.DocTipoFor(key, options.ExentoDocTipo);
            if (docTipo is not { } tipo || !ReceptorDocRules.IsSupportedDocTipo(tipo))
                continue;
            var label = string.IsNullOrWhiteSpace(entry.Label)
                ? ReceptorDocRules.LabelFor(key)!
                : entry.Label.Trim();
            result.Add(new ReceptorConditionOption(key, label, tipo, entry.CondicionIvaReceptorId));
        }
        return result;
    }
}
