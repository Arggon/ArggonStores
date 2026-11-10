using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;

/// <summary>
/// #974 receptor: fail fast on a malformed <c>Billing:Receptor</c> section (unknown keys, duplicate
/// or non-positive CondicionIVAReceptorId, impossible DNI bounds). An EMPTY seed is valid — it is
/// the default fail-closed state until the contador signs the table.
/// </summary>
public sealed class BillingReceptorOptionsValidator : IValidateOptions<BillingReceptorOptions>
{
    public ValidateOptionsResult Validate(string? name, BillingReceptorOptions options)
    {
        var failures = new List<string>();

        if (options.Dni.MinDigits < 1 || options.Dni.MaxDigits < options.Dni.MinDigits
            || options.Dni.MaxDigits > ReceptorDocRules.MaxDocNroDigits)
        {
            failures.Add("Billing:Receptor:Dni requires 1 <= MinDigits <= MaxDigits <= 11.");
        }

        // Keep Exento on CUIT (80) until the contador answers Q3/Q4. 86/87 (CUIL/CDI) stay off.
        if (options.ExentoDocTipo != ReceptorDocRules.DocTipoCuit)
            failures.Add("Billing:Receptor:ExentoDocTipo must be 80 (CUIT) until the contador answers Q3/Q4.");

        if (options.DefaultCondition is { Length: > 0 } def && !ReceptorDocRules.IsKnownKey(def))
            failures.Add($"Billing:Receptor:DefaultCondition '{def}' is not a known receptor condition.");

        foreach (var key in options.SupportedConditions ?? [])
        {
            if (!ReceptorDocRules.IsKnownKey(key))
                failures.Add($"Billing:Receptor:SupportedConditions has unknown key '{key}'.");
        }

        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        var seenIds = new HashSet<int>();
        foreach (var entry in options.ConditionSeed)
        {
            if (!ReceptorDocRules.IsKnownKey(entry.Key))
                failures.Add($"Billing:Receptor:ConditionSeed has unknown key '{entry.Key}'.");
            else if (!seenKeys.Add(entry.Key))
                failures.Add($"Billing:Receptor:ConditionSeed repeats key '{entry.Key}'.");
            if (entry.CondicionIvaReceptorId <= 0)
                failures.Add($"Billing:Receptor:ConditionSeed '{entry.Key}' needs a positive CondicionIvaReceptorId.");
            else if (!seenIds.Add(entry.CondicionIvaReceptorId))
                failures.Add("Billing:Receptor:ConditionSeed repeats a CondicionIvaReceptorId.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
