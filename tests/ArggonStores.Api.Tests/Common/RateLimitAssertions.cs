using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Shared assertions for the 429 rate-limit contract: status code, Retry-After
/// header and JSON body (task-issue-38). Extracted from the identical blocks
/// previously duplicated across the rate-limit test suites.
/// </summary>
public static class RateLimitAssertions
{
    public static async Task AssertTooManyRequestsAsync(
        HttpResponseMessage response,
        bool assertErrorField = false)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.True(response.Headers.Contains("Retry-After"), "429 response must include Retry-After header");

        var retryAfterValue = response.Headers.GetValues("Retry-After").First();
        Assert.True(int.TryParse(retryAfterValue, out var retryAfterSeconds),
            $"Retry-After must be a positive integer, got '{retryAfterValue}'");
        Assert.InRange(retryAfterSeconds, 1, 60);

        var body = await response.Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
        Assert.NotNull(body);
        if (assertErrorField)
        {
            Assert.True(body!.ContainsKey("error"), "429 response must include error field");
        }
        Assert.True(body!.ContainsKey("retryAfter"), "429 response must include retryAfter field");
        Assert.True(body["retryAfter"].ValueKind == JsonValueKind.Number, "retryAfter must be a number");
    }
}
