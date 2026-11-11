using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ArggonStores.Domain.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Renders Legal's #1173 template (<c>docs/legal/constancia-art10ter.es-AR.md</c>):
/// strips YAML front matter, expands flat tokens, and evaluates <c>{{#if}}</c> blocks.
/// Dates are formatted as <c>dd/MM/yyyy HH:mm</c> in America/Argentina/Buenos_Aires.
/// </summary>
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
            // Flat (non-nested) composites — IfBlock is non-greedy to the first {{/if}}.
            ["KindIsArrepentimientoRefundDecided"] = kindIsArrepentimiento && model.IsRefundDecided,
            ["KindIsArrepentimientoRefundPending"] = kindIsArrepentimiento && !model.IsRefundDecided,
            ["HasDeliveryChannel"] = model.HasDeliveryChannel,
            // Same wiring as HasDeliveryChannel; IsRefundPending is the template otherwise branch.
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
        // Legal: never render DecidedAt/EffectiveAt while IsRefundDecided is false
        // (and never emit the word "pendiente" inside the "quedó asentada el" sentence).
        var decided = model.IsRefundDecided && model.DecidedAtUtc is { } decidedUtc
            ? FormatArt(decidedUtc)
            : string.Empty;
        var effective = model.IsRefundDecided && model.EffectiveAtUtc is { } effectiveUtc
            ? FormatArt(effectiveUtc)
            : string.Empty;

        // Single-pass token map (Reviewer L): values must not re-introduce {{tokens}}.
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

        // Reviewer N1 / #1181: allowlisted TemplateKey column is provenance; body has no templateKey= marker.
        return body;
    }

    internal static string StripFrontMatter(string raw)
    {
        if (string.IsNullOrEmpty(raw))
            return string.Empty;

        // YAML front matter: leading --- ... ---
        if (!raw.StartsWith("---", StringComparison.Ordinal))
            return raw;

        var end = raw.IndexOf("\n---", 3, StringComparison.Ordinal);
        if (end < 0)
            return raw;

        var after = end + "\n---".Length;
        // tolerate ---\r\n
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
