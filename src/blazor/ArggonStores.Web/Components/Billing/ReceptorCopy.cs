using System.Globalization;

namespace ArggonStores.Web.Components.Billing;





public static class ReceptorCopy
{
    public const string Heading = "Datos para tu factura";
    public const string Lead = "Con estos datos te emitimos la factura de tu suscripción todos los meses.";
    public const string Loading = "Cargando tus datos de facturación…";
    public const string LoadError = "No pudimos cargar tus datos de facturación. Probá de nuevo.";
    public const string Retry = "Reintentar";
    public const string Empty = "Para emitirte la factura de tu suscripción necesitamos tu condición frente al IVA y tu CUIT o DNI. Completalos antes de tu próximo cobro.";
    public const string Prefilled = "Tomamos estos datos de los datos fiscales de tu tienda. Revisalos y tocá Guardar para usarlos en tu factura.";
    public const string Saving = "Guardando tus datos de facturación…";
    public const string Saved = "Guardamos tus datos de facturación.";
    public const string ConditionLegend = "Condición frente al IVA";
    public const string DniOptionHelp = "Elegilo si no tenés CUIT. Te facturamos con tu DNI.";
    public const string DocTypeLabel = "Tipo de documento";
    public const string CuitLabel = "CUIT";
    public const string CuitHelp = "11 números, con o sin guiones.";
    public const string DniLabel = "DNI";
    public const string DniHelp = "Solo números. Podés escribirlo con o sin puntos.";
    public const string NameLabel = "Nombre o razón social";
    public const string NameHelp = "Tal como figura en ARCA.";
    public const string CuitOrDniLabel = "CUIT o DNI";
    public const string StepLocked = "Primero completá tus datos para la factura. Después conectás el medio de pago.";
    public const string Step1 = "Paso 1 de 2 · Datos para tu factura";
    public const string Step2 = "Paso 2 de 2 · Medio de pago";
    public const string StepUnlocked = "Listo. Ahora conectá tu medio de pago.";
    public const string FailedTitle = "No pudimos emitir tu factura";
    public const string FailedBody = "Cobramos tu suscripción, pero faltan tus datos de facturación para emitir la factura. Completalos y volvemos a intentar emitirla.";
    public const string FailedBodyAlt = "Cobramos tu suscripción, pero faltan tus datos de facturación para emitir la factura. Completalos así podemos emitirla.";
    public const string FailedCta = "Completar datos para tu factura";
    public const string SavedAfterFailure = "Recibimos tus datos. Vamos a volver a intentar emitir tu factura pendiente. Algunas facturas pueden necesitar una revisión manual antes de emitirse. Cuando esté emitida, la vas a ver en tus constancias.";
    public const string SavedAfterFailureAlt = "Recibimos tus datos. Tu factura pendiente queda en revisión y la vas a ver en tus constancias cuando esté emitida.";
    public const string LayoutBanner = "Falta un dato para emitir la factura de tu suscripción.";
    public const string LayoutBannerCta = "Completar datos";
    public const string Edit = "Editar";
    public const string Cancel = "Cancelar";
    public const string Save = "Guardar";
    public const string ConditionRequired = "Elegí tu condición frente al IVA.";
    public const string CuitRequired = "Ingresá tu CUIT.";
    public const string CuitInvalid = "El CUIT debe tener 11 dígitos y un dígito verificador válido.";
    public const string DniRequired = "Ingresá tu DNI.";
    public const string NameRequired = "Ingresá tu nombre o razón social.";
    public const string NameTooLong = "El nombre o razón social puede tener hasta 200 caracteres.";
    public const string SaveError = "No pudimos guardar tus datos. Revisá tu conexión y probá de nuevo.";
    public const string Conflict = "Alguien cambió estos datos mientras editabas. Recargá para ver la versión actual.";
    public const string Reload = "Recargar";
    public const string ReadOnlyNote = "Solo lectura: no podés cambiar los datos de facturación con tu acceso actual.";
    public const string ReadOnlyEmpty = "Todavía no hay datos de facturación cargados para esta tienda.";
    public const string StoreDetailsHelperLead = "Estos datos son para el ticket. Los datos para la factura de tu suscripción se cargan en ";
    public const string StoreDetailsHelperLink = "Mi suscripción";
    public const string SummaryNumber = "Número";
    public const string OptionsLoading = "Cargando las condiciones frente al IVA…";
    public const string OptionsError = "No pudimos cargar las condiciones frente al IVA. Probá de nuevo.";
    public const string OptionsNone = "Por ahora no podemos mostrarte las condiciones frente al IVA. Probá de nuevo más tarde. Tus datos guardados no se pierden.";
    public const string SaveNeedsOptions = "Para guardar, primero tienen que cargarse las condiciones frente al IVA.";
    public const string ConditionNoLongerOffered = "La condición que tenías guardada ya no está disponible. Elegí otra para que podamos emitir tu factura.";

    public const string SectionHref = "/inventory/subscription#receptor-billing";


    public static string DocTypeSwitched(string docLabel) =>
        $"Cambiaste la condición: ahora te pedimos tu {docLabel}.";


    public static string DniInvalid(int min, int max) =>
        min == max
            ? $"El DNI debe tener {min.ToString(CultureInfo.InvariantCulture)} números."
            : $"El DNI debe tener entre {min.ToString(CultureInfo.InvariantCulture)} y {max.ToString(CultureInfo.InvariantCulture)} números.";


    public static IReadOnlyList<string> All { get; } =
    [
        Heading, Lead, Loading, LoadError, Retry, Empty, Prefilled, Saving, Saved, ConditionLegend, DniOptionHelp,
        DocTypeLabel, CuitLabel, CuitHelp, DniLabel, DniHelp, NameLabel, NameHelp, CuitOrDniLabel, StepLocked, Step1, Step2,
        StepUnlocked, FailedTitle, FailedBody, FailedBodyAlt, FailedCta, SavedAfterFailure, SavedAfterFailureAlt,
        LayoutBanner, LayoutBannerCta, Edit, Cancel, Save, ConditionRequired, CuitRequired, CuitInvalid, DniRequired,
        NameRequired, NameTooLong, SaveError, Conflict, Reload, ReadOnlyNote, ReadOnlyEmpty, StoreDetailsHelperLead,
        StoreDetailsHelperLink, SummaryNumber, OptionsLoading, OptionsError, OptionsNone, SaveNeedsOptions,
        ConditionNoLongerOffered, DocTypeSwitched(CuitLabel), DocTypeSwitched(DniLabel), DniInvalid(7, 8), DniInvalid(8, 8),
    ];
}


public static class ReceptorDocFormat
{
    public static string Digits(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : new string(value.Where(char.IsAsciiDigit).ToArray());


    public static string Normalize(string? value) =>
        string.IsNullOrEmpty(value)
            ? string.Empty
            : new string(value.Where(c => c is not ('.' or '-' or ' ')).ToArray()).Trim();

    public static string FormatCuit(string? value)
    {
        var d = Normalize(value);
        return d.Length == 11 && d.All(char.IsAsciiDigit) ? $"{d[..2]}-{d[2..10]}-{d[10..]}" : value ?? string.Empty;
    }

    public static string FormatDni(string? value)
    {
        var d = Normalize(value);
        if (d.Length == 0 || !d.All(char.IsAsciiDigit))
            return value ?? string.Empty;
        var groups = new List<string>();
        for (var end = d.Length; end > 0; end -= 3)
            groups.Insert(0, d[Math.Max(0, end - 3)..end]);
        return string.Join('.', groups);
    }

    public static string Format(string? docTipoLabel, string? value) =>
        string.Equals(docTipoLabel, ReceptorCopy.DniLabel, StringComparison.Ordinal) ? FormatDni(value) : FormatCuit(value);

    public static bool IsValidDni(string normalized, int min, int max) =>
        normalized.Length >= min && normalized.Length <= max
        && normalized.All(char.IsAsciiDigit)
        && normalized.Any(c => c != '0');
}
