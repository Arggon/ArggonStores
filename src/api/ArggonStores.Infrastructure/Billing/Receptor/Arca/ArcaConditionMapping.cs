using ArggonStores.Shared.Billing;

namespace ArggonStores.Infrastructure.Billing.Receptor.Arca;


public sealed record ArcaConditionMapRule(int ArcaId, string Key, string ArcaDescription);




















public static class ArcaConditionMapping
{

    public static readonly IReadOnlyList<ArcaConditionMapRule> DefaultRules =
    [
        new(1, ReceptorDocRules.ResponsableInscripto, "IVA Responsable Inscripto"),
        new(4, ReceptorDocRules.Exento, "IVA Sujeto Exento"),
        new(5, ReceptorDocRules.ConsumidorFinal, "Consumidor Final"),
        new(6, ReceptorDocRules.Monotributo, "Responsable Monotributo"),
    ];


    public static IReadOnlyList<ArcaConditionMapRule> EffectiveRules(ArcaReceptorOptions options) =>
        options.ConditionMap.Count == 0
            ? DefaultRules
            : options.ConditionMap
                .Select(entry => new ArcaConditionMapRule(entry.ArcaId, entry.Key, entry.Description ?? string.Empty))
                .ToList();


    public static string? ResolveKey(int arcaId, IReadOnlyList<ArcaConditionMapRule> rules)
    {
        foreach (var rule in rules)
        {
            if (rule.ArcaId == arcaId)
                return rule.Key;
        }
        return null;
    }
}
