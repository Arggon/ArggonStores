namespace ArggonStores.Shared.Billing;

/// <summary>
/// <c>GET /api/billing/receptor/condition-options</c> (Designer SPEC §8.0). The API keeps the
/// ARCA <c>CondicionIVAReceptorId</c> values server-side: no field here carries them, so Web can
/// never render one by accident (AC-23).
/// </summary>
public sealed class ReceptorConditionOptionsDto
{
    /// <summary>Options in display order, already filtered by the server allowlist.</summary>
    public List<ReceptorConditionOptionDto> Options { get; set; } = [];

    /// <summary>Configured default key, only when it is one of <see cref="Options"/>.</summary>
    public string? DefaultCondition { get; set; }

    public ReceptorDniRulesDto Dni { get; set; } = new();

    /// <summary>"arca" | "seed" | "cache" | "none".</summary>
    public string Source { get; set; } = "none";
}

public sealed class ReceptorConditionOptionDto
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;

    /// <summary>"CUIT" | "DNI" (visible label, never the numeric DocTipo).</summary>
    public string DocTipoLabel { get; set; } = string.Empty;
}

public sealed class ReceptorDniRulesDto
{
    public int MinDigits { get; set; } = ReceptorDocRules.DefaultDniMinDigits;
    public int MaxDigits { get; set; } = ReceptorDocRules.DefaultDniMaxDigits;
}

/// <summary><c>GET /api/billing/receptor</c> (Designer SPEC §8.1).</summary>
public sealed class ReceptorProfileDto
{
    /// <summary>Saved condition key, or null when no profile was saved.</summary>
    public string? Condition { get; set; }

    /// <summary>Visible label of the saved condition (so the read view works when options fail).</summary>
    public string? ConditionLabel { get; set; }

    public string? DocTipoLabel { get; set; }
    public string? DocNro { get; set; }
    public string? Name { get; set; }

    /// <summary>Computed server-side from the saved profile only (prefill/default never count).</summary>
    public bool IsComplete { get; set; }

    public string? DefaultCondition { get; set; }

    /// <summary>Prefill from the ticket fiscal data, only when no profile was saved yet.</summary>
    public ReceptorPrefillDto? Prefill { get; set; }

    /// <summary>Optimistic concurrency token for the PUT (409 on mismatch).</summary>
    public int Version { get; set; }

    /// <summary>At least one paid-cycle invoice failed closed for missing receptor data.</summary>
    public bool HasPendingReceptorFailure { get; set; }

    /// <summary>
    /// True only in API builds that include the once-only re-queue after a valid save (SPEC §8.3).
    /// It is a capability report, not a feature gate. Web switches R-15/R-16 vs the -alt copy on
    /// this field only (AC-24); a missing field means false.
    /// </summary>
    public bool ReceptorRequeueEnabled { get; set; }
}

public sealed class ReceptorPrefillDto
{
    public string? Condition { get; set; }
    public string? DocNro { get; set; }
    public string? Name { get; set; }
}

/// <summary><c>PUT /api/billing/receptor</c> body.</summary>
public sealed class UpdateReceptorProfileRequest
{
    public string? Condition { get; set; }
    public string? DocNro { get; set; }
    public string? Name { get; set; }
    public int Version { get; set; }
}
