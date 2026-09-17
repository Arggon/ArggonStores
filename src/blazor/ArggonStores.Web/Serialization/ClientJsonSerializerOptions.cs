using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArggonStores.Web.Serialization;

/// <summary>
/// The single source of truth for the JSON options the Blazor WASM client uses
/// on the wire (registered in <c>Program.cs</c> and injected into
/// <c>ApiClient</c> and friends). Exposed as an accessible static instance so
/// contract tests can assert against the REAL client options instead of
/// hand-rolled copies that drift out of sync (task-issue-41).
/// </summary>
public static class ClientJsonSerializerOptions
{
    public static JsonSerializerOptions Default { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip
    };
}
