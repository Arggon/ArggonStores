using System.Globalization;

namespace ArggonStores.Domain.Billing;

/// <summary>
/// Shared store-name scrubber for evidentiary documents (constancia body, #1180 Legal renderer).
/// Strips CR/LF/NUL/controls, Unicode line/paragraph separators (U+2028/U+2029),
/// and markdown link/emphasis metacharacters <c>[]()*</c> so a forged name cannot
/// become a live <c>&lt;a href&gt;</c> after <c>MarkdownLiteToHtml</c> (Security #1215 P2).
/// </summary>
public static class StoreNameSanitizer
{
    public const int ForDocumentMaxLength = 120;

    /// <summary>Sanitize a merchant-controlled store name for embedding in a document body.</summary>
    public static string ForDocument(string? storeName, int maxLength = ForDocumentMaxLength)
    {
        if (string.IsNullOrEmpty(storeName))
            return string.Empty;
        if (maxLength <= 0)
            return string.Empty;

        var buffer = new char[Math.Min(storeName.Length, maxLength)];
        var n = 0;
        foreach (var ch in storeName)
        {
            if (n >= maxLength)
                break;
            if (ch is '\r' or '\n' or '\0')
                continue;
            if (char.IsControl(ch))
                continue;
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                continue;
            // Neutralize markdown link/emphasis so "[x](javascript:...)" cannot form a link.
            if (ch is '[' or ']' or '(' or ')' or '*')
                continue;
            buffer[n++] = ch;
        }

        return n == 0 ? string.Empty : new string(buffer, 0, n);
    }
}
