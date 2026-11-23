using System.Text.Json;
using ArggonStores.Web.Models;
using ArggonStores.Web.Serialization;
using Xunit;

namespace ArggonStores.Web.Tests.Services;










public class ProblemDetailsClientContractTests
{
    [Fact]
    public void ApiShapedCamelCaseProblemDetails_Deserializes_ViaSharedClientOptions()
    {


        const string json = """
            {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"One or more validation errors occurred.","status":400,"detail":"The Name field is required.","errors":{"Name":["The Name field is required."]},"productId":"prod-1"}
            """;

        var problemDetails = JsonSerializer.Deserialize<ProblemDetails>(json, ClientJsonSerializerOptions.Default);

        Assert.NotNull(problemDetails);
        Assert.Equal("One or more validation errors occurred.", problemDetails!.Title);
        Assert.Equal(400, problemDetails.Status);
        Assert.Equal("The Name field is required.", problemDetails.Detail);
        Assert.True(problemDetails.Errors!.ContainsKey("Name"));
        Assert.True(problemDetails.Extensions!.ContainsKey("productId"));
    }

    [Fact]
    public void TryGetProblemDetails_ParsesApiShapedBody_ThroughSharedClientOptions()
    {
        const string json = """{"title":"Validation Error","detail":"The Name field is required."}""";

        var ex = new ApiException(400, json, "fallback");

        Assert.True(ex.TryGetProblemDetails(out var problemDetails));
        Assert.Equal("Validation Error", problemDetails!.Title);
        Assert.Equal("The Name field is required.", problemDetails.Detail);
    }
}
