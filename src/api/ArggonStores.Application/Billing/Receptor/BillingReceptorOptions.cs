using ArggonStores.Shared.Billing;

namespace ArggonStores.Application.Billing.Receptor;

/// <summary>
/// #974 receptor (task-974-receptor-doc-required): the <b>single config point</b>
/// (<c>Billing:Receptor</c>) for the platform subscription Factura C receptor (Designer SPEC §4).
/// <para>
/// <b>Fail-closed by default:</b> <see cref="ConditionSeed"/> is empty until the contador signs the
/// <c>CondicionIVAReceptorId</c> table from a homologation
/// <c>FEParamGetCondicionIvaReceptor(ClaseCmp="C")</c> response (SPEC Q1). With an empty seed and no
/// ARCA adapter the options list is empty, no profile can be saved, and the worker fails closed
/// with <c>RECEIVER_CUIT_MISSING</c>. Never hard-code blog IDs here.
/// </para>
/// </summary>
public sealed class BillingReceptorOptions
{
    public const string SectionName = "Billing:Receptor";

    /// <summary>Default allowlist and display order when <see cref="SupportedConditions"/> is not configured.</summary>
    public static readonly IReadOnlyList<string> DefaultSupportedConditions = ReceptorDocRules.KnownKeys;

    /// <summary>
    /// Preselected key when there is nothing to prefill. [PENDIENTE CONTADOR] product rule
    /// (Legal answer 2): Consumidor final + DNI. Only applied when the key is in the options list.
    /// </summary>
    public string? DefaultCondition { get; set; } = ReceptorDocRules.ConsumidorFinal;

    /// <summary>
    /// Allowlist, order = display order. Null → <see cref="DefaultSupportedConditions"/>.
    /// (Kept nullable: the configuration binder appends to non-empty default arrays.)
    /// </summary>
    public string[]? SupportedConditions { get; set; }

    /// <summary>
    /// Contador-signed table: key → ARCA <c>CondicionIVAReceptorId</c>. EMPTY until signed (SPEC Q1).
    /// Used only until the ARCA adapter (task-974-rece-wsfe-adapter) provides the live list.
    /// </summary>
    public List<ReceptorConditionSeedEntry> ConditionSeed { get; set; } = [];

    /// <summary>DNI length bounds. [ASSUMPTION] 7–8 digits (Legal answer 5); contador confirms.</summary>
    public ReceptorDniOptions Dni { get; set; } = new();

    /// <summary>
    /// DocTipo for "IVA Sujeto Exento". [ASSUMPTION] 80 (CUIT) pending contador (Legal answer 3) —
    /// configuration, not code.
    /// </summary>
    public int ExentoDocTipo { get; set; } = ReceptorDocRules.DocTipoCuit;

    /// <summary>
    /// When false (default), saving a complete profile does <b>not</b> re-queue invoices that
    /// failed with <c>RECEIVER_CUIT_MISSING</c>, and the API reports
    /// <c>receptorRequeueEnabled=false</c> so Web shows the no-promise copy (SPEC AC-24).
    /// When true, the first complete save re-queues each such invoice once (idempotent per hook)
    /// inside the <c>CbteFch</c> window and flags out-of-window ones for manual review.
    /// </summary>
    public bool RequeueEnabled { get; set; }

    public IReadOnlyList<string> EffectiveSupportedConditions =>
        SupportedConditions is { Length: > 0 } configured ? configured : DefaultSupportedConditions;
}

public sealed class ReceptorConditionSeedEntry
{
    public string Key { get; set; } = string.Empty;
    public int CondicionIvaReceptorId { get; set; }

    /// <summary>Optional label override; empty → <see cref="ReceptorDocRules.LabelFor"/>.</summary>
    public string? Label { get; set; }
}

public sealed class ReceptorDniOptions
{
    public int MinDigits { get; set; } = ReceptorDocRules.DefaultDniMinDigits;
    public int MaxDigits { get; set; } = ReceptorDocRules.DefaultDniMaxDigits;
}
