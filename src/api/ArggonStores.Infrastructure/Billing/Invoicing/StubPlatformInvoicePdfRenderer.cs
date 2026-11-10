using System.Globalization;
using System.Text;
using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Infrastructure.Billing.Invoicing;

/// <summary>
/// Deterministic PDF stand-in for #974 — emits a minimal valid PDF that embeds CAE + QR
/// as a PDF text operator (no PDF library, no network). Replace when the production
/// renderer lands. Content-Type is honestly <c>application/pdf</c>.
/// Legal-required PDF fields belong on the real renderer leaf — not this stub.
/// </summary>
public sealed class StubPlatformInvoicePdfRenderer : IPlatformInvoicePdfRenderer
{
    internal const int MaxPayloadChars = 200;

    public Task<PlatformInvoicePdfResult> RenderAsync(
        PlatformInvoicePdfRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Cae);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.QrUrl);
        PlatformFacturaCMoney.EnsureArsAmount(request.AmountArs);

        // QR first so the truncated stub payload keeps the link; truncate before escaping.
        var text =
            $"QR {request.QrUrl} " +
            $"CAE {request.Cae} Vto {request.CaeFchVto:yyyy-MM-dd} " +
            $"FACTURA {request.InvoiceLetter} " +
            $"CUIT {request.IssuerCuit} " +
            $"PtoVta {request.PtoVta} Nro {request.CbteNro} " +
            $"Importe {request.AmountArs.ToString("0.00", CultureInfo.InvariantCulture)} {request.Currency} " +
            $"Receptor DocTipo {request.ReceiverDocTipo} DocNro {request.ReceiverDocNro}";

        return Task.FromResult(new PlatformInvoicePdfResult(
            BuildMinimalPdf(text),
            "application/pdf"));
    }

    /// <summary>Minimal PDF 1.4 with one page and a single ASCII text show-string.</summary>
    internal static byte[] BuildMinimalPdf(string payload)
    {
        var ascii = new string(payload.Select(c => c <= 0x7F ? c : '?').ToArray());
        if (ascii.Length > MaxPayloadChars)
            ascii = ascii[..MaxPayloadChars];

        var escaped = ascii
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("(", "\\(", StringComparison.Ordinal)
            .Replace(")", "\\)", StringComparison.Ordinal);

        var content = $"BT /F1 8 Tf 10 100 Td ({escaped}) Tj ET\n";
        var contentLen = Encoding.ASCII.GetByteCount(content);

        var objects = new[]
        {
            "1 0 obj<< /Type /Catalog /Pages 2 0 R >>endobj\n",
            "2 0 obj<< /Type /Pages /Kids [3 0 R] /Count 1 >>endobj\n",
            "3 0 obj<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 200] /Contents 4 0 R /Resources<< /Font<< /F1 5 0 R >> >> >>endobj\n",
            $"4 0 obj<< /Length {contentLen} >>stream\n{content}endstream\nendobj\n",
            "5 0 obj<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>endobj\n",
        };

        var header = "%PDF-1.4\n";
        var offsets = new int[objects.Length];
        var pos = Encoding.ASCII.GetByteCount(header);
        for (var i = 0; i < objects.Length; i++)
        {
            offsets[i] = pos;
            pos += Encoding.ASCII.GetByteCount(objects[i]);
        }

        var sb = new StringBuilder(header);
        foreach (var obj in objects)
            sb.Append(obj);

        var xrefStart = pos;
        sb.Append($"xref\n0 {objects.Length + 1}\n");
        sb.Append("0000000000 65535 f \n");
        foreach (var offset in offsets)
            sb.Append($"{offset:D10} 00000 n \n");
        sb.Append($"trailer<< /Size {objects.Length + 1} /Root 1 0 R >>\n");
        sb.Append($"startxref\n{xrefStart}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }
}
