using System.Text.Json;

namespace ArggonStores.Web.Models;

public class ApiResponse<T>
{
    public T? Data { get; set; }
    public bool Success { get; set; }
    public string? Message { get; set; }
}

public class ApiException : Exception
{
    public int StatusCode { get; }
    public string? ResponseBody { get; }
    public string? RetryAfter { get; init; }

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public ApiException(int statusCode, string? responseBody, string? message) : base(GetMessage(responseBody, message))
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }

    public bool TryGetProblemDetails(out ProblemDetails? problemDetails)
    {
        if (string.IsNullOrEmpty(ResponseBody))
        {
            problemDetails = null;
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(ResponseBody);
            var root = doc.RootElement;
            if (root.TryGetProperty("type", out _) || root.TryGetProperty("title", out _) || root.TryGetProperty("detail", out _))
            {
                problemDetails = JsonSerializer.Deserialize<ProblemDetails>(ResponseBody, _jsonOptions);
                return problemDetails != null;
            }
        }
        catch
        {
        }

        problemDetails = null;
        return false;
    }

    private static string GetMessage(string? responseBody, string? fallback)
    {
        if (string.IsNullOrEmpty(responseBody))
            return fallback ?? "An error occurred";

        try
        {
            using var doc = JsonDocument.Parse(responseBody);
            var root = doc.RootElement;

            if (root.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
            {
                var d = detail.GetString();
                if (!string.IsNullOrEmpty(d)) return d;
            }

            if (root.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
            {
                var t = title.GetString();
                if (!string.IsNullOrEmpty(t)) return t;
            }

            if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
            {
                var e = error.GetString();
                if (!string.IsNullOrEmpty(e)) return e;
            }

            if (responseBody.Length <= 300)
                return responseBody;

            return responseBody[..300] + "...";
        }
        catch
        {
            return fallback ?? "An error occurred";
        }
    }
}

public record ProblemDetails
{
    public string? Type { get; init; }
    public string? Title { get; init; }
    public int? Status { get; init; }
    public string? Detail { get; init; }
    public Dictionary<string, JsonElement>? Errors { get; init; }
}

public class StockVersionResponse
{
    public string? StockVersion { get; set; }
}


