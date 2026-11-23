namespace ArggonStores.Shared.Billing;






public sealed class ReceptorConditionOptionsDto
{

    public List<ReceptorConditionOptionDto> Options { get; set; } = [];


    public string? DefaultCondition { get; set; }

    public ReceptorDniRulesDto Dni { get; set; } = new();


    public string Source { get; set; } = "none";
}

public sealed class ReceptorConditionOptionDto
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;


    public string DocTipoLabel { get; set; } = string.Empty;
}

public sealed class ReceptorDniRulesDto
{
    public int MinDigits { get; set; } = ReceptorDocRules.DefaultDniMinDigits;
    public int MaxDigits { get; set; } = ReceptorDocRules.DefaultDniMaxDigits;
}


public sealed class ReceptorProfileDto
{

    public string? Condition { get; set; }


    public string? ConditionLabel { get; set; }

    public string? DocTipoLabel { get; set; }
    public string? DocNro { get; set; }
    public string? Name { get; set; }


    public bool IsComplete { get; set; }

    public string? DefaultCondition { get; set; }


    public ReceptorPrefillDto? Prefill { get; set; }


    public int Version { get; set; }


    public bool HasPendingReceptorFailure { get; set; }






    public bool ReceptorRequeueEnabled { get; set; }
}

public sealed class ReceptorPrefillDto
{
    public string? Condition { get; set; }
    public string? DocNro { get; set; }
    public string? Name { get; set; }
}


public sealed class UpdateReceptorProfileRequest
{
    public string? Condition { get; set; }
    public string? DocNro { get; set; }
    public string? Name { get; set; }
    public int Version { get; set; }
}
