using System.Globalization;
using System.Text.RegularExpressions;

namespace ArggonStores.Web.Helpers;

/// <summary>
/// User-facing labels for published Merchant Agreement / DPA version ids.
/// Raw ids (e.g. <c>2026-10-28-draft-744</c>) stay on the wire and in acceptance
/// records; chrome must use <see cref="FormatUserFacingLabel"/> instead.
/// Draft vs final: payload has no status field, so a version id that contains
/// <c>draft</c> (ordinal ignore-case) is draft; otherwise final.
/// </summary>
public static class MerchantAgreementVersionDisplay
{
    private static readonly Regex LeadingDate = new(
        @"^(?<y>\d{4})-(?<m>\d{2})-(?<d>\d{2})",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool IsDraftVersion(string? versionId) =>
        !string.IsNullOrWhiteSpace(versionId)
        && versionId.Contains("draft", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Date from the version id's leading YYYY-MM-DD as DD/MM/yyyy.
    /// </summary>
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

    /// <summary>
    /// Draft → "Versión del DD/MM/AAAA (borrador)"; final → "Vigente desde DD/MM/AAAA".
    /// Returns null when the id has no leading date.
    /// </summary>
    public static string? FormatUserFacingLabel(string? versionId)
    {
        if (!TryFormatVersionDate(versionId, out var date))
            return null;
        return IsDraftVersion(versionId)
            ? $"Versión del {date} (borrador)"
            : $"Vigente desde {date}";
    }
}
