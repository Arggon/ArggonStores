namespace ArggonStores.Application.Export;

/// <summary>
/// Neutralizes CSV formula injection (OWASP). Cells that start with = + - @ TAB, CR or LF
/// are prefixed with a single quote so spreadsheet apps treat them as text.
/// </summary>
public static class CsvFormulaGuard
{
    public static string Neutralize(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var first = value[0];
        if (first is '=' or '+' or '-' or '@' or '\t' or '\r' or '\n')
            return "'" + value;

        return value;
    }

    /// <summary>Escape for RFC4180 CSV and neutralize leading formula characters.</summary>
    public static string Cell(string? value)
    {
        var neutralized = Neutralize(value);
        if (neutralized.IndexOfAny(['"', ',', '\r', '\n']) >= 0)
            return "\"" + neutralized.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        return neutralized;
    }
}
