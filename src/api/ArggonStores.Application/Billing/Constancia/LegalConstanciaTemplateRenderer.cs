using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Renders Legal's #1173 template (<c>docs/legal/constancia-art10ter.es-AR.md</c>):
/// strips YAML front matter, expands flat tokens, and evaluates <c>{{#if}}</c> blocks.
/// Dates are formatted as <c>dd/MM/yyyy HH:mm</c> in America/Argentina/Buenos_Aires.
/// </summary>
public sealed class LegalConstanciaTemplateRenderer : IConstanciaTemplateRenderer
{
    // TODO(#1181): switch to ConstanciaTemplateKeys.Art10TerV1 + EmbedMarker when #1181 lands on dev.
    public const string LegalTemplateKey = "constancia.art10ter.v1";
    public const string EmbeddedResourceName = "ArggonStores.Application.Billing.Constancia.constancia-art10ter.es-AR.md";

    private static readonly TimeZoneInfo Art =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private static readonly Regex IfBlock = new(
        @"\{\{#if\s+(\w+)\}\}(.*?)\{\{/if\}\}",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Lazy<string> TemplateBody = new(LoadAndStripFrontMatter);

    public string TemplateKey => LegalTemplateKey;

    public string Render(ConstanciaTemplateModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var body = TemplateBody.Value;
        var flags = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["KindIsBaja"] = model.KindIsBaja
                || string.Equals(model.Kind, SubscriptionCancelReasons.Baja, StringComparison.Ordinal),
            ["KindIsArrepentimiento"] = model.KindIsArrepentimiento
                || string.Equals(model.Kind, SubscriptionCancelReasons.Arrepentimiento, StringComparison.Ordinal),
            ["HasDeliveryChannel"] = model.HasDeliveryChannel,
        };

        body = IfBlock.Replace(body, m =>
        {
            var name = m.Groups[1].Value;
            var inner = m.Groups[2].Value;
            return flags.TryGetValue(name, out var on) && on ? inner : string.Empty;
        });

        var requested = FormatArt(model.RequestedAtUtc);
        var decided = FormatArt(model.DecidedAtUtc);

        // Single-pass token map (Reviewer L): values must not re-introduce {{tokens}}.
        var tokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["{{Kind}}"] = model.Kind,
            ["{{TramiteId}}"] = model.TramiteId,
            ["{{StoreName}}"] = PlaceholderConstanciaTemplateRenderer.SanitizeStoreName(model.StoreName),
            ["{{RequestedAt}}"] = requested,
            ["{{DecidedAt}}"] = decided,
            ["{{ChannelLabel}}"] = model.ChannelLabel ?? string.Empty,
            ["{{MaskedEmail}}"] = model.MaskedEmail ?? string.Empty,
        };
        foreach (var (token, value) in tokens)
            body = body.Replace(token, value, StringComparison.Ordinal);

        // Exact EmbedMarker format expected by #1181 EnsureTemplateRenderedBody
        // (ConstanciaTemplateKeys.EmbedMarker(key) => "templateKey=" + key).
        // TODO(#1181): switch to ConstanciaTemplateKeys.EmbedMarker(Art10TerV1) after #1181 on dev.
        const string embedMarker = "templateKey=" + LegalTemplateKey;
        if (!body.Contains(embedMarker, StringComparison.Ordinal))
            body = embedMarker + Environment.NewLine + body;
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

    internal static string FormatArt(DateTime utc)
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
