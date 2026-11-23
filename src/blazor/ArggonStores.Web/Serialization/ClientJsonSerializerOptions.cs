using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArggonStores.Web.Serialization;








public static class ClientJsonSerializerOptions
{
    public static JsonSerializerOptions Default { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip
    };
}
