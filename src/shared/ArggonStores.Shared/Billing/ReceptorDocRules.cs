using ArggonStores.Shared.Store;

namespace ArggonStores.Shared.Billing;

/// <summary>
/// #974 receptor (task-974-receptor-doc-required): the single mapping class for the receptor of
/// the platform subscription Factura C. It owns only condition <b>key → DocTipo</b> and
/// <b>key → es-AR label</b>. It never owns ARCA <c>CondicionIVAReceptorId</c> values: those come
/// from <c>FEParamGetCondicionIvaReceptor(ClaseCmp="C")</c> (or the contador-signed seed until the
/// adapter exists) through the API's condition source.
/// <para>
/// DocTipo codes are verified in the WSFEv1 v4.8 manual (validation 10115): 80 = CUIT,
/// 86 = CUIL, 87 = CDI, 96 = DNI. Monotributo / Responsable Inscripto → CUIT and
/// Consumidor final → DNI follow the leaf. Exento → CUIT is an <b>assumption pending the
/// contador</b>, so the API reads it from configuration instead of this class.
/// </para>
/// <para>
/// "IVA No Responsable" and "Sujeto No Categorizado" are deliberately <b>not</b> keys here, so the
/// API can never offer them (Legal answer 4; contador confirms with the live list).
/// </para>
/// </summary>
public static class ReceptorDocRules
{
    public const string Monotributo = "Monotributo";
    public const string ResponsableInscripto = "ResponsableInscripto";
    public const string Exento = "Exento";
    public const string ConsumidorFinal = "ConsumidorFinal";

    public const int DocTipoCuit = 80;
    public const int DocTipoCuil = 86;
    public const int DocTipoCdi = 87;
    public const int DocTipoDni = 96;

    /// <summary>Default DNI length bounds [ASSUMPTION, Legal answer 5]; the API serves the configured ones.</summary>
    public const int DefaultDniMinDigits = 7;
    public const int DefaultDniMaxDigits = 8;

    /// <summary>WSFEv1 <c>DocNro</c> is Long(11): no document can be longer.</summary>
    public const int MaxDocNroDigits = 11;

    public const int NameMaxLength = 200;

    /// <summary>Every key the platform knows, in the default display order.</summary>
    public static readonly IReadOnlyList<string> KnownKeys =
    [
        Monotributo,
        ResponsableInscripto,
        Exento,
        ConsumidorFinal,
    ];

    public static bool IsKnownKey(string? key) =>
        key is not null && KnownKeys.Contains(key, StringComparer.Ordinal);

    /// <summary>es-AR label served by the API (Designer SPEC R-08a..d). Null for unknown keys.</summary>
    public static string? LabelFor(string? key) => key switch
    {
        Monotributo => "Responsable Monotributo",
        ResponsableInscripto => "IVA Responsable Inscripto",
        Exento => "IVA Sujeto Exento",
        ConsumidorFinal => "Consumidor final",
        _ => null,
    };

    /// <summary>
    /// DocTipo for a key. <paramref name="exentoDocTipo"/> comes from configuration
    /// (<c>Billing:Receptor:ExentoDocTipo</c>, [ASSUMPTION] 80 pending contador). Null for unknown keys.
    /// </summary>
    public static int? DocTipoFor(string? key, int exentoDocTipo) => key switch
    {
        Monotributo or ResponsableInscripto => DocTipoCuit,
        Exento => exentoDocTipo,
        ConsumidorFinal => DocTipoDni,
        _ => null,
    };

    /// <summary>Visible document label ("CUIT" / "DNI" / …). Never a numeric code.</summary>
    public static string? DocTipoLabel(int? docTipo) => docTipo switch
    {
        DocTipoCuit => "CUIT",
        DocTipoCuil => "CUIL",
        DocTipoCdi => "CDI",
        DocTipoDni => "DNI",
        _ => null,
    };

    public static bool IsSupportedDocTipo(int docTipo) =>
        docTipo is DocTipoCuit or DocTipoCuil or DocTipoCdi or DocTipoDni;

    /// <summary>Strips dots, dashes and spaces (DNI may be typed as 12.345.678).</summary>
    public static string NormalizeDocNro(string? value) =>
        value is null
            ? string.Empty
            : new string(value.Where(c => c is not ('.' or '-' or ' ')).ToArray());

    /// <summary>DNI rule: only digits, between min and max, not all zeros. No check digit exists.</summary>
    public static bool IsValidDni(string? value, int minDigits, int maxDigits)
    {
        var digits = NormalizeDocNro(value);
        if (digits.Length < minDigits || digits.Length > maxDigits) return false;
        if (!digits.All(char.IsAsciiDigit)) return false;
        return digits.Any(c => c != '0');
    }

    /// <summary>
    /// Validates a document number for a DocTipo. CUIT/CUIL use the mod-11 check digit
    /// (<see cref="CuitRules"/>); DNI uses the configured length bounds.
    /// </summary>
    public static bool IsValidDocNro(int docTipo, string? value, int dniMinDigits, int dniMaxDigits) => docTipo switch
    {
        DocTipoCuit or DocTipoCuil => CuitRules.IsValid(NormalizeDocNro(value)),
        DocTipoDni => IsValidDni(value, dniMinDigits, dniMaxDigits),
        DocTipoCdi => NormalizeDocNro(value) is { Length: > 0 and <= MaxDocNroDigits } cdi
            && cdi.All(char.IsAsciiDigit) && cdi.Any(c => c != '0'),
        _ => false,
    };

    /// <summary>Name rule: 1–200 characters after trim.</summary>
    public static bool IsValidName(string? value) =>
        value is not null && value.Trim().Length is > 0 and <= NameMaxLength;
}

/// <summary>ProblemDetails field keys for the receptor profile PUT (Designer SPEC §5).</summary>
public static class ReceptorProfileErrorFields
{
    public const string Condition = "receptor.condition";
    public const string DocNro = "receptor.docNro";
    public const string Name = "receptor.name";
}

/// <summary>ProblemDetails <c>code</c> values for the receptor profile API.</summary>
public static class ReceptorProfileErrorCodes
{
    public const string Validation = "receptor_validation";
    public const string VersionConflict = "receptor_version_conflict";
    public const string OptionsUnavailable = "receptor_options_unavailable";
}
