using ArggonStores.Shared.Cart;
using ErrorOr;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Extensions;

public static class ErrorHttpMapper
{
    public static (int StatusCode, string Message) Map(Error error) => error.Type switch
    {
        ErrorType.Conflict => (StatusCodes.Status409Conflict, error.Description),
        ErrorType.NotFound => (StatusCodes.Status404NotFound, string.Empty),
        ErrorType.Validation => (StatusCodes.Status400BadRequest, error.Description),
        _ => (StatusCodes.Status500InternalServerError, error.Description)
    };

    public static ActionResult ToActionResult(this ControllerBase controller, Error error)
    {
        var (statusCode, message) = Map(error);

        // Coded validation errors become RFC 9457 ProblemDetails with machine-readable
        // extensions; non-coded validation errors keep the legacy string body for
        // backward compatibility. Metadata is optional — an empty dictionary is a no-op.
        if (statusCode == StatusCodes.Status400BadRequest
            && !string.IsNullOrEmpty(error.Code)
            && error.Metadata is not null)
        {
            var problem = new ProblemDetails
            {
                Title = "Bad Request",
                Type = "about:blank",
                Detail = message,
                Status = statusCode
            };

            problem.Extensions[CartErrorCodes.CodeKey] = error.Code;

            // Reserved ProblemDetails member names must not be shadowed by extension data.
            foreach (var (key, value) in error.Metadata)
            {
                if (key is nameof(ProblemDetails.Title) or nameof(ProblemDetails.Type)
                    or nameof(ProblemDetails.Detail) or nameof(ProblemDetails.Status)
                    or nameof(ProblemDetails.Instance) or "traceId")
                {
                    continue;
                }

                problem.Extensions[key] = value;
            }

            return controller.BadRequest(problem);
        }

        return statusCode switch
        {
            StatusCodes.Status409Conflict => controller.Conflict(message),
            StatusCodes.Status404NotFound => controller.NotFound(),
            StatusCodes.Status400BadRequest => controller.BadRequest(message),
            _ => controller.StatusCode(statusCode, message)
        };
    }
}
