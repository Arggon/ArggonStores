using ArggonStores.Shared.Billing;

namespace ArggonStores.Application.Billing.Receptor;












public sealed class BillingReceptorOptions
{
    public const string SectionName = "Billing:Receptor";


    public static readonly IReadOnlyList<string> DefaultSupportedConditions = ReceptorDocRules.KnownKeys;





    public string? DefaultCondition { get; set; } = ReceptorDocRules.ConsumidorFinal;





    public string[]? SupportedConditions { get; set; }





    public List<ReceptorConditionSeedEntry> ConditionSeed { get; set; } = [];


    public ReceptorDniOptions Dni { get; set; } = new();





    public int ExentoDocTipo { get; set; } = ReceptorDocRules.DocTipoCuit;

    public IReadOnlyList<string> EffectiveSupportedConditions =>
        SupportedConditions is { Length: > 0 } configured ? configured : DefaultSupportedConditions;
}

public sealed class ReceptorConditionSeedEntry
{
    public string Key { get; set; } = string.Empty;
    public int CondicionIvaReceptorId { get; set; }


    public string? Label { get; set; }
}

public sealed class ReceptorDniOptions
{
    public int MinDigits { get; set; } = ReceptorDocRules.DefaultDniMinDigits;
    public int MaxDigits { get; set; } = ReceptorDocRules.DefaultDniMaxDigits;
}
