using ArggonStores.Shared.Privacy;
using ArggonStores.Web.Services;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Web.Tests.Common;

public static class TestDataTransferConsent
{
    public const string TextVersion = "2026-12-11";

    public const string Text =
        "Consiento expresamente que mis datos personales se transfieran a Hostinger International Ltd., "
        + "que aloja ArggonStores en Brasil, para que el servicio pueda funcionar (Ley 25.326, art. 12). "
        + "Podés leer más en la Política de privacidad.";

    public const string NewTabHint = " (se abre en otra pestaña)";

    public const string ShownText =
        "Consiento expresamente que mis datos personales se transfieran a Hostinger International Ltd., "
        + "que aloja ArggonStores en Brasil, para que el servicio pueda funcionar (Ley 25.326, art. 12). "
        + "Podés leer más en la Política de privacidad" + NewTabHint + ".";

    public static IInternationalTransferConsent Disabled { get; } = Create(enabled: false);

    public static IInternationalTransferConsent Enabled(string textVersion = TextVersion, string text = Text) =>
        Create(true, textVersion, text);

    private static InternationalTransferConsent Create(bool enabled, string textVersion = TextVersion, string text = Text) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Features:InternationalTransferConsent:Enabled"] = enabled ? "true" : "false",
            ["Features:InternationalTransferConsent:Provider"] = "Hostinger International Ltd.",
            ["Features:InternationalTransferConsent:Country"] = "Brasil",
            ["Features:InternationalTransferConsent:TextVersion"] = textVersion,
            ["Features:InternationalTransferConsent:Text"] = text
        }).Build());
}
