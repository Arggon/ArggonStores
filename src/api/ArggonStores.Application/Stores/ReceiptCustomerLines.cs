namespace ArggonStores.Application.Stores;

/// <summary>
/// Optional buyer lines for the POS ticket. A sale without a customer is a
/// "Consumidor Final" sale and prints nothing extra (the ticket stays as before);
/// a sale linked to a Clientes entry prints its name and, when set, its DNI/CUIT.
/// Pure so the copy is unit-testable without rendering a PDF.
/// </summary>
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
