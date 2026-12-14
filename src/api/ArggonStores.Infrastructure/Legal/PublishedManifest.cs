using System.Text.Json;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Infrastructure.Legal;

internal readonly record struct PublishedLegalText(
    Guid Id,
    short DocumentType,
    string Name,
    string Locale,
    string Version,
    string Sha256,
    string File,
    bool Superseded);

internal static class PublishedManifest
{
    public const string FileName = "published-manifest.json";

    public static IReadOnlyList<PublishedLegalText> Read(ReadOnlyMemory<byte> json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray().Select(ReadRow).ToArray();
    }

    public static IReadOnlyList<PublishedLegalText> ReadEmbedded() =>
        Read(ReadEmbeddedFile(FileName));

    public static IReadOnlyList<PublishedLegalText> ReadEmbedded(string version, MerchantAgreementDocumentType? documentType = null)
    {
        var rows = ReadEmbedded()
            .Where(row => row.Version == version && (documentType is null || row.DocumentType == (short)documentType))
            .ToArray();
        return rows.Length > 0
            ? rows
            : throw new InvalidOperationException($"published-manifest.json lists no {documentType?.ToString() ?? "document"} for version {version}.");
    }

    public static byte[] ReadEmbeddedFile(string file)
    {
        var assembly = typeof(PublishedManifest).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith(file, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded legal text: {file}");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static PublishedLegalText ReadRow(JsonElement entry) =>
        new(
            entry.GetProperty("id").GetGuid(),
            entry.GetProperty("dtype").GetInt16(),
            entry.GetProperty("name").GetString()!,
            entry.GetProperty("locale").GetString()!,
            entry.GetProperty("version").GetString()!,
            entry.GetProperty("sha").GetString()!,
            entry.GetProperty("file").GetString()!,
            entry.TryGetProperty("superseded", out var superseded) && superseded.ValueKind == JsonValueKind.True);
}
