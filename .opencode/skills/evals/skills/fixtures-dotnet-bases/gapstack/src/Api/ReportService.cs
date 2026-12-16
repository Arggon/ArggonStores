using System.Text.Json;
using System.Text.RegularExpressions;
using Gap.Domain;

namespace Gap.Api;

public class ReportService
{
    public string BuildReport(IEnumerable<Order> orders)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        var json = JsonSerializer.Serialize(orders, options);
        var regex = new Regex(@"[A-Z]{2,}");
        var matches = regex.Matches(json);
        return $"orders:{matches.Count}\n{json}";
    }
}
