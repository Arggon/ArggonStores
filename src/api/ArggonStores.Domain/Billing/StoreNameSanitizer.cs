using System.Globalization;

namespace ArggonStores.Domain.Billing;







public static class StoreNameSanitizer
{
    public const int ForDocumentMaxLength = 120;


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

            if (ch is '[' or ']' or '(' or ')' or '*')
                continue;
            buffer[n++] = ch;
        }

        return n == 0 ? string.Empty : new string(buffer, 0, n);
    }
}
