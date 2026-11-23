using ArggonStores.Shared.Store;

namespace ArggonStores.Shared.Billing;


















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


    public const int DefaultDniMinDigits = 7;
    public const int DefaultDniMaxDigits = 8;


    public const int MaxDocNroDigits = 11;

    public const int NameMaxLength = 200;


    public static readonly IReadOnlyList<string> KnownKeys =
    [
        Monotributo,
        ResponsableInscripto,
        Exento,
        ConsumidorFinal,
    ];

    public static bool IsKnownKey(string? key) =>
        key is not null && KnownKeys.Contains(key, StringComparer.Ordinal);


    public static string? LabelFor(string? key) => key switch
    {
        Monotributo => "Responsable Monotributo",
        ResponsableInscripto => "IVA Responsable Inscripto",
        Exento => "IVA Sujeto Exento",
        ConsumidorFinal => "Consumidor final",
        _ => null,
    };





    public static int? DocTipoFor(string? key, int exentoDocTipo) => key switch
    {
        Monotributo or ResponsableInscripto => DocTipoCuit,
        Exento => exentoDocTipo,
        ConsumidorFinal => DocTipoDni,
        _ => null,
    };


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


    public static string NormalizeDocNro(string? value) =>
        value is null
            ? string.Empty
            : new string(value.Where(c => c is not ('.' or '-' or ' ')).ToArray());


    public static bool IsValidDni(string? value, int minDigits, int maxDigits)
    {
        var digits = NormalizeDocNro(value);
        if (digits.Length < minDigits || digits.Length > maxDigits) return false;
        if (!digits.All(char.IsAsciiDigit)) return false;
        return digits.Any(c => c != '0');
    }





    public static bool IsValidDocNro(int docTipo, string? value, int dniMinDigits, int dniMaxDigits) => docTipo switch
    {
        DocTipoCuit or DocTipoCuil => CuitRules.IsValid(NormalizeDocNro(value)),
        DocTipoDni => IsValidDni(value, dniMinDigits, dniMaxDigits),
        DocTipoCdi => NormalizeDocNro(value) is { Length: > 0 and <= MaxDocNroDigits } cdi
            && cdi.All(char.IsAsciiDigit) && cdi.Any(c => c != '0'),
        _ => false,
    };


    public static bool IsValidName(string? value) =>
        value is not null && value.Trim().Length is > 0 and <= NameMaxLength;
}


public static class ReceptorProfileErrorFields
{
    public const string Condition = "receptor.condition";
    public const string DocNro = "receptor.docNro";
    public const string Name = "receptor.name";
}


public static class ReceptorProfileErrorCodes
{
    public const string Validation = "receptor_validation";
    public const string VersionConflict = "receptor_version_conflict";
    public const string OptionsUnavailable = "receptor_options_unavailable";
}
