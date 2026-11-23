using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ArggonStores.Domain.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Billing.Constancia;






public sealed class LegalConstanciaTemplateRenderer : IConstanciaTemplateRenderer
{
    public const string EmbeddedResourceName = "ArggonStores.Application.Billing.Constancia.constancia-art10ter.es-AR.md";

    private static readonly TimeZoneInfo Art =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private static readonly Regex IfBlock = new(
        @"\{\{#if\s+(\w+)\}\}(.*?)\{\{/if\}\}",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Lazy<string> TemplateBody = new(LoadAndStripFrontMatter);

    public string TemplateKey => ConstanciaTemplateKeys.Art10TerV1;

    public string Render(ConstanciaTemplateModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var body = TemplateBody.Value;
        var kindIsBaja = model.KindIsBaja
            || string.Equals(model.Kind, SubscriptionCancelReasons.Baja, StringComparison.Ordinal);
        var kindIsArrepentimiento = model.KindIsArrepentimiento
            || string.Equals(model.Kind, SubscriptionCancelReasons.Arrepentimiento, StringComparison.Ordinal);
        var flags = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["KindIsBaja"] = kindIsBaja,
            ["KindIsArrepentimiento"] = kindIsArrepentimiento,

            ["KindIsArrepentimientoRefundDecided"] = kindIsArrepentimiento && model.IsRefundDecided,
            ["KindIsArrepentimientoRefundPending"] = kindIsArrepentimiento && !model.IsRefundDecided,
            ["HasDeliveryChannel"] = model.HasDeliveryChannel,

            ["IsRefundDecided"] = model.IsRefundDecided,
            ["IsRefundPending"] = !model.IsRefundDecided,
        };

        body = IfBlock.Replace(body, m =>
        {
            var name = m.Groups[1].Value;
            var inner = m.Groups[2].Value;
            return flags.TryGetValue(name, out var on) && on ? inner : string.Empty;
        });

        var requested = FormatArt(model.RequestedAtUtc);
        var issued = FormatArt(model.IssuedAtUtc);


        var decided = model.IsRefundDecided && model.DecidedAtUtc is { } decidedUtc
            ? FormatArt(decidedUtc)
            : string.Empty;
        var effective = model.IsRefundDecided && model.EffectiveAtUtc is { } effectiveUtc
            ? FormatArt(effectiveUtc)
            : string.Empty;


        var tokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["{{Kind}}"] = model.Kind,
            ["{{TramiteId}}"] = model.TramiteId,
            ["{{StoreName}}"] = StoreNameSanitizer.ForDocument(model.StoreName),
            ["{{RequestedAt}}"] = requested,
            ["{{IssuedAt}}"] = issued,
            ["{{DecidedAt}}"] = decided,
            ["{{EffectiveAt}}"] = effective,
            ["{{ChannelLabel}}"] = model.ChannelLabel ?? string.Empty,
            ["{{MaskedEmail}}"] = model.MaskedEmail ?? string.Empty,
        };
        foreach (var (token, value) in tokens)
            body = body.Replace(token, value, StringComparison.Ordinal);


        return body;
    }

    internal static string StripFrontMatter(string raw)
    {
        if (string.IsNullOrEmpty(raw))
            return string.Empty;


        if (!raw.StartsWith("---", StringComparison.Ordinal))
            return raw;

        var end = raw.IndexOf("\n---", 3, StringComparison.Ordinal);
        if (end < 0)
            return raw;

        var after = end + "\n---".Length;

        if (after < raw.Length && raw[after] == '\r')
            after++;
        if (after < raw.Length && raw[after] == '\n')
            after++;
        return raw[after..];
    }

    public static string FormatArt(DateTime utc)
    {
        var utcTime = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utcTime, Art);
        return local.ToString("dd/MM/yyyy HH:mm");
    }

    private static string LoadAndStripFrontMatter()
    {
        var asm = typeof(LegalConstanciaTemplateRenderer).Assembly;
        using var stream = asm.GetManifestResourceStream(EmbeddedResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded constancia template '{EmbeddedResourceName}' not found. "
                + "Available: "
                + string.Join(", ", asm.GetManifestResourceNames()));
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return StripFrontMatter(reader.ReadToEnd());
    }
}
