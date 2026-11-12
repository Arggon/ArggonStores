using System.Globalization;
using System.Text;
using ArggonStores.Shared.Billing;

namespace ArggonStores.Infrastructure.Billing.Receptor.Arca;

/// <summary>One row of the ARCA <c>Desc</c> → internal receptor key table.</summary>
public sealed record ArcaConditionMapRule(string ArcaDescription, string Key);

/// <summary>
/// Maps <c>FEParamGetCondicionIvaReceptor(ClaseCmp="C")</c> rows to the four
/// <see cref="ReceptorDocRules"/> keys through an <b>explicit, data-driven table</b> (never a
/// switch, never hard-coded IDs: the IDs always come from the ARCA response).
/// <para>
/// <b>[REQUIRES LEGAL/CONTADOR CONFIRMATION — Q1 residual, 2026-11-12]</b> The live parameter
/// list makes the IDs current, but it does not self-sign the description → internal key mapping.
/// The default rules below are the minimal set the platform knows; Legal/contador must confirm
/// before the billing flags turn on. Until then the adapter stays inert and this table is the only
/// place that decision lives. A wiring can override the table entirely through
/// <see cref="ArcaReceptorOptions.ConditionMap"/> (data, not code) so the contador can correct it
/// without a deploy of logic.
/// </para>
/// <para>
/// Rows whose ARCA description is not in the effective table (for example "IVA No Responsable",
/// "Sujeto No Categorizado", "Proveedor del Exterior") are dropped — AC-23: the platform can never
/// offer them. Rows are matched by description because the internal keys intentionally do not own
/// ARCA numeric IDs.
/// </para>
/// </summary>
public static class ArcaConditionMapping
{
    /// <summary>
    /// Default table. Descriptions come from the ARCA parameter list; only the four internal keys
    /// the product supports appear here. [PENDIENTE CONTADOR — Q1 residual]
    /// </summary>
    public static readonly IReadOnlyList<ArcaConditionMapRule> DefaultRules =
    [
        new("IVA Responsable Inscripto", ReceptorDocRules.ResponsableInscripto),
        new("Responsable Monotributo", ReceptorDocRules.Monotributo),
        new("IVA Sujeto Exento", ReceptorDocRules.Exento),
        new("Consumidor Final", ReceptorDocRules.ConsumidorFinal),
    ];

    /// <summary>Configured override table when present; otherwise <see cref="DefaultRules"/>.</summary>
    public static IReadOnlyList<ArcaConditionMapRule> EffectiveRules(ArcaReceptorOptions options) =>
        options.ConditionMap.Count == 0
            ? DefaultRules
            : options.ConditionMap
                .Select(entry => new ArcaConditionMapRule(entry.Description, entry.Key))
                .ToList();

    /// <summary>Internal key for an ARCA description, or null when the row must be dropped.</summary>
    public static string? ResolveKey(string? description, IReadOnlyList<ArcaConditionMapRule> rules)
    {
        var normalized = NormalizeDescription(description);
        if (normalized.Length == 0)
            return null;
        foreach (var rule in rules)
        {
            if (NormalizeDescription(rule.ArcaDescription) == normalized)
                return rule.Key;
        }
        return null;
    }

    /// <summary>
    /// Normalizes an ARCA description: trim, collapse whitespace, drop diacritics and case so
    /// "IVA Sujeto Exento" / "iva  sujeto exento" match the same rule. Never used to invent a row.
    /// </summary>
    public static string NormalizeDescription(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var pendingSpace = false;
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }
            builder.Append(char.ToUpperInvariant(ch));
        }
        return builder.ToString().Trim();
    }
}
