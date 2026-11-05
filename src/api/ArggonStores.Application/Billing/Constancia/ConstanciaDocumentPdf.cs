using System.Text;
using System.Text.RegularExpressions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Renders a frozen constancia ContentBody as a readable PDF (QuestPDF Community).
/// Adds an explicit emission stamp in ART so downloads always show issue date/time (#1207 Legal).
/// </summary>
public static class ConstanciaDocumentPdf
{
    static ConstanciaDocumentPdf()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    private static readonly Regex Heading = new(@"^#{1,3}\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex Bold = new(@"\*\*([^*]+)\*\*", RegexOptions.Compiled);
    private static readonly Regex TableSep = new(@"^\|[\s\-:|]+\|$", RegexOptions.Compiled);

    public static byte[] Render(
        string kind,
        string tramiteId,
        string issuedAtArt,
        string contentBody)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(tramiteId);
        ArgumentException.ThrowIfNullOrWhiteSpace(issuedAtArt);
        contentBody ??= string.Empty;

        var blocks = Flatten(contentBody);

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontSize(11).FontFamily("Arial"));

                page.Header().Column(h =>
                {
                    h.Item().Text($"Constancia de {kind}").Bold().FontSize(16);
                    h.Item().Text($"Código: {tramiteId}").FontSize(11);
                    h.Item().Text($"Emisión: {issuedAtArt} (hora Argentina)").FontSize(10);
                    h.Item().PaddingTop(6).LineHorizontal(0.5f);
                });

                page.Content().PaddingTop(12).Column(col =>
                {
                    col.Spacing(6);
                    foreach (var block in blocks)
                    {
                        if (block.IsHeading)
                            col.Item().Text(block.Text).Bold().FontSize(13);
                        else if (block.IsTableRow)
                            col.Item().Text(block.Text).FontSize(10);
                        else
                            col.Item().Text(block.Text);
                    }
                });

                page.Footer().AlignCenter().Text(t =>
                {
                    t.Span("Arggon Stores · constancia art. 10 ter · ").FontSize(8);
                    t.Span("página ").FontSize(8);
                    t.CurrentPageNumber().FontSize(8);
                });
            });
        }).GeneratePdf();
    }

    /// <summary>Format UTC instant as dd/MM/yyyy HH:mm in America/Argentina/Buenos_Aires.</summary>
    public static string FormatIssuedAtArt(DateTime createdAtUtc) =>
        LegalConstanciaTemplateRenderer.FormatArt(createdAtUtc);

    private static List<Block> Flatten(string md)
    {
        var lines = md.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var blocks = new List<Block>();
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (string.IsNullOrWhiteSpace(line))
                continue;
            if (TableSep.IsMatch(line))
                continue;

            var heading = Heading.Match(line);
            if (heading.Success)
            {
                blocks.Add(new Block(StripBold(heading.Groups[1].Value.Trim()), IsHeading: true, IsTableRow: false));
                continue;
            }

            if (line.StartsWith('|') && line.EndsWith('|'))
            {
                var cells = line.Trim('|').Split('|').Select(c => StripBold(c.Trim()));
                blocks.Add(new Block(string.Join(" — ", cells), IsHeading: false, IsTableRow: true));
                continue;
            }

            blocks.Add(new Block(StripBold(line), IsHeading: false, IsTableRow: false));
        }

        return blocks;
    }

    private static string StripBold(string s) => Bold.Replace(s, "$1");

    private readonly record struct Block(string Text, bool IsHeading, bool IsTableRow);
}
