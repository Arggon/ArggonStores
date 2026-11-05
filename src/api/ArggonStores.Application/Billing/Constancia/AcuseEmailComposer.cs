using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ArggonStores.Domain.Billing;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Renders the B1 acuse email (Disp. 954 art. 5) from the embedded ES-AR template.
/// Separate from the art. 10 ter constancia renderer (Legal).
/// </summary>
public static class AcuseEmailComposer
{
    private static readonly TimeZoneInfo Art =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private static readonly Lazy<string> TemplateBody = new(LoadAndStripFrontMatter);

    public sealed record Rendered(string Subject, string TextBody, string HtmlBody);

    public static Rendered Compose(
        string kind,
        string tramiteId,
        string storeName,
        DateTime requestedAtUtc,
        string miSuscripcionUrl)
    {
        var safeName = StoreNameSanitizer.ForDocument(storeName);
        var requested = FormatArt(requestedAtUtc);
        var body = TemplateBody.Value
            .Replace("{{Kind}}", kind, StringComparison.Ordinal)
            .Replace("{{TramiteId}}", tramiteId, StringComparison.Ordinal)
            .Replace("{{StoreName}}", safeName, StringComparison.Ordinal)
            .Replace("{{RequestedAt}}", requested, StringComparison.Ordinal)
            .Replace("{{MiSuscripcionUrl}}", miSuscripcionUrl, StringComparison.Ordinal);

        // Real HTML: headings/paragraphs/table — not markdown stuffed into <pre>.
        var html = MarkdownLiteToHtml(body);
        return new Rendered(
            AcuseEmailTemplates.SubjectFor(kind, tramiteId),
            body.Trim(),
            html);
    }

    internal static string FormatArt(DateTime utc)
    {
        var utcTime = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utcTime, Art);
        return local.ToString("dd/MM/yyyy HH:mm");
    }

    internal static string StripFrontMatter(string raw) =>
        LegalConstanciaTemplateRenderer.StripFrontMatter(raw);

    private static string LoadAndStripFrontMatter()
    {
        var asm = typeof(AcuseEmailComposer).Assembly;
        using var stream = asm.GetManifestResourceStream(AcuseEmailTemplates.EmbeddedResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded acuse template '{AcuseEmailTemplates.EmbeddedResourceName}' not found. "
                + "Available: "
                + string.Join(", ", asm.GetManifestResourceNames()));
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return StripFrontMatter(reader.ReadToEnd());
    }

    /// <summary>Minimal markdown→HTML for the acuse/constancia body (headings, bold, tables, links, paragraphs).
    /// Link hrefs are restricted to absolute http/https (Security #1215 P2).</summary>
    public static string MarkdownLiteToHtml(string md)
    {
        var lines = md.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var sb = new StringBuilder();
        sb.Append("<div style=\"font-family:system-ui,sans-serif;line-height:1.45;color:#111\">");
        var inTable = false;
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (string.IsNullOrWhiteSpace(line))
            {
                if (inTable)
                {
                    sb.Append("</table>");
                    inTable = false;
                }
                continue;
            }

            if (line.StartsWith("|", StringComparison.Ordinal) && line.EndsWith("|", StringComparison.Ordinal))
            {
                // Skip markdown separator rows.
                var cells = line.Trim('|').Split('|');
                if (cells.All(c => c.Trim().All(ch => ch == '-' || ch == ':' || ch == ' ')))
                    continue;
                if (!inTable)
                {
                    sb.Append("<table style=\"border-collapse:collapse;margin:0.75em 0\">");
                    inTable = true;
                }
                sb.Append("<tr>");
                foreach (var cell in cells)
                    sb.Append("<td style=\"border:1px solid #ccc;padding:4px 8px\">")
                        .Append(Inline(cell.Trim()))
                        .Append("</td>");
                sb.Append("</tr>");
                continue;
            }

            if (inTable)
            {
                sb.Append("</table>");
                inTable = false;
            }

            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                sb.Append("<h3>").Append(Inline(line[4..].Trim())).Append("</h3>");
                continue;
            }

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                sb.Append("<h2>").Append(Inline(line[3..].Trim())).Append("</h2>");
                continue;
            }

            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                sb.Append("<h1>").Append(Inline(line[2..].Trim())).Append("</h1>");
                continue;
            }

            sb.Append("<p>").Append(Inline(line)).Append("</p>");
        }

        if (inTable)
            sb.Append("</table>");
        sb.Append("</div>");
        return sb.ToString();
    }

    private static readonly Regex Link = new(
        @"\[([^\]]+)\]\(([^)]+)\)",
        RegexOptions.Compiled);

    private static readonly Regex Bold = new(
        @"\*\*([^*]+)\*\*",
        RegexOptions.Compiled);

    private static string Inline(string text)
    {
        // Escape first, then re-introduce safe tags for bold/links.
        // Link hrefs are allowlisted to http/https only (Security #1215 P2 stored XSS).
        var encoded = WebUtility.HtmlEncode(text);
        encoded = Link.Replace(encoded, m =>
        {
            var label = m.Groups[1].Value;
            var hrefEncoded = m.Groups[2].Value;
            // Decode entities so javascript&#58; / mixed-case schemes are still caught.
            var href = WebUtility.HtmlDecode(hrefEncoded);
            if (!IsSafeHttpOrHttpsHref(href))
                return label; // plain text — no actionable href
            return $"<a href=\"{WebUtility.HtmlEncode(href.Trim())}\">{label}</a>";
        });
        // Bold markers were encoded as ** still (asterisks aren't special in HtmlEncode).
        encoded = Bold.Replace(encoded, m => $"<strong>{m.Groups[1].Value}</strong>");
        return encoded;
    }

    /// <summary>
    /// Absolute http/https only. Rejects javascript:/data:/vbscript:/relative/scheme-relative
    /// and entity-encoded lookalikes after <see cref="WebUtility.HtmlDecode"/>.
    /// </summary>
    internal static bool IsSafeHttpOrHttpsHref(string? href)
    {
        if (string.IsNullOrWhiteSpace(href))
            return false;

        var trimmed = href.Trim();
        if (trimmed.Any(static ch => char.IsControl(ch) || char.IsWhiteSpace(ch)))
            return false;

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return false;

        return uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            || uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
    }
}
