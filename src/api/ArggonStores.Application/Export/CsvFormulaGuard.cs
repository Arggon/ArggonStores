namespace ArggonStores.Application.Export;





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


    public static string Cell(string? value)
    {
        var neutralized = Neutralize(value);
        if (neutralized.IndexOfAny(['"', ',', '\r', '\n']) >= 0)
            return "\"" + neutralized.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        return neutralized;
    }
}
