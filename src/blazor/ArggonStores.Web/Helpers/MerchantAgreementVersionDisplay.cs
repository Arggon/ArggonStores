using System.Globalization;
using System.Text.RegularExpressions;

namespace ArggonStores.Web.Helpers;








public static class MerchantAgreementVersionDisplay
{
    private static readonly Regex LeadingDate = new(
        @"^(?<y>\d{4})-(?<m>\d{2})-(?<d>\d{2})",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool IsDraftVersion(string? versionId) =>
        !string.IsNullOrWhiteSpace(versionId)
        && versionId.Contains("draft", StringComparison.OrdinalIgnoreCase);




    public static bool TryFormatVersionDate(string? versionId, out string ddMMyyyy)
    {
        ddMMyyyy = string.Empty;
        if (string.IsNullOrWhiteSpace(versionId))
            return false;
        var m = LeadingDate.Match(versionId.Trim());
        if (!m.Success)
            return false;
        if (!int.TryParse(m.Groups["y"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var y)
            || !int.TryParse(m.Groups["m"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var mo)
            || !int.TryParse(m.Groups["d"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var d))
            return false;
        try
        {
            ddMMyyyy = new DateOnly(y, mo, d).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }





    public static string? FormatUserFacingLabel(string? versionId)
    {
        if (!TryFormatVersionDate(versionId, out var date))
            return null;
        return IsDraftVersion(versionId)
            ? $"Versión del {date} (borrador)"
            : $"Vigente desde {date}";
    }
}
