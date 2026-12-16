using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Clean.Domain;

namespace Clean.Api;

public partial class ReportService
{
    [GeneratedRegex(@"[A-Z]{2,}")]
    private static partial Regex UpperCodeRegex();

    public string BuildReport(IReadOnlyList<Order> orders)
    {
        var json = JsonSerializer.Serialize(orders, CleanJsonContext.Default.IReadOnlyListOrder);
        var count = UpperCodeRegex().Matches(json).Count;
        return $"orders:{count}\n{json}";
    }
}

[JsonSerializable(typeof(IReadOnlyList<Order>))]
internal partial class CleanJsonContext : JsonSerializerContext
{
}
