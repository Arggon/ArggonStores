namespace ArggonStores.Application.Marketplace;

public class SearchRequest
{
    public string? Query { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }
}
