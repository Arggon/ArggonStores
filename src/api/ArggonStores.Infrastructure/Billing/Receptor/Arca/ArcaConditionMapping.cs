using ArggonStores.Shared.Billing;

namespace ArggonStores.Infrastructure.Billing.Receptor.Arca;

/// <summary>One row of the ARCA <c>CondicionIVAReceptorId</c> → internal receptor key table.</summary>
public sealed record ArcaConditionMapRule(int ArcaId, string Key, string ArcaDescription);

/// <summary>
/// Maps <c>FEParamGetCondicionIvaReceptor(ClaseCmp="C")</c> rows to the four
/// <see cref="ReceptorDocRules"/> keys through an <b>explicit, data-driven table</b> (never a
/// switch). The IDs are the official ARCA <c>CondicionIVAReceptorId</c> values from RG 4291 /
/// WSFEv1 v4.8 (<c>FEParamGetCondicionIvaReceptor</c>); they are documented here, never invented,
/// and the live response is still the only source of the IDs actually used.
/// <para>
/// <b>Q1 mapping — official ARCA IDs; revisit with contador.</b> The live parameter list makes the
/// IDs current but does not self-sign the ID → internal-key decision. Legal/contador must confirm
/// this table before the billing flags turn on. A wiring can override the table entirely through
/// <see cref="ArcaReceptorOptions.ConditionMap"/> (data, not code).
/// </para>
/// <para>
/// The other official IDs (<c>7</c> Sujeto No Categorizado, <c>8</c>/<c>9</c> exterior,
/// <c>10</c> Ley 19.640, <c>13</c> Monotributista Social, <c>15</c> No Alcanzado, <c>16</c>
/// Promovido) are deliberately <b>not</b> offered: the platform only issues the product's four
/// conditions, so those rows are dropped (AC-23) even though ARCA returns them.
/// </para>
/// </summary>
public static class ArcaConditionMapping
{
    /// <summary>Official ARCA <c>CondicionIVAReceptorId</c> values for the four internal keys.</summary>
    public static readonly IReadOnlyList<ArcaConditionMapRule> DefaultRules =
    [
        new(1, ReceptorDocRules.ResponsableInscripto, "IVA Responsable Inscripto"),
        new(4, ReceptorDocRules.Exento, "IVA Sujeto Exento"),
        new(5, ReceptorDocRules.ConsumidorFinal, "Consumidor Final"),
        new(6, ReceptorDocRules.Monotributo, "Responsable Monotributo"),
    ];

    /// <summary>Configured override table when present; otherwise <see cref="DefaultRules"/>.</summary>
    public static IReadOnlyList<ArcaConditionMapRule> EffectiveRules(ArcaReceptorOptions options) =>
        options.ConditionMap.Count == 0
            ? DefaultRules
            : options.ConditionMap
                .Select(entry => new ArcaConditionMapRule(entry.ArcaId, entry.Key, entry.Description ?? string.Empty))
                .ToList();

    /// <summary>Internal key for an ARCA <c>Id</c>, or null when the row must be dropped.</summary>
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
