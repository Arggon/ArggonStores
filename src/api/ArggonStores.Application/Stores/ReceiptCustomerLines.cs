namespace ArggonStores.Application.Stores;







public static class ReceiptCustomerLines
{
    public static IReadOnlyList<(string Label, string Value)> Build(string? customerName, string? customerDocument)
    {
        if (string.IsNullOrWhiteSpace(customerName))
            return [];
        var lines = new List<(string, string)> { ("Cliente: ", customerName.Trim()) };
        if (!string.IsNullOrWhiteSpace(customerDocument))
            lines.Add(("DNI/CUIT: ", customerDocument.Trim()));
        return lines;
    }
}
