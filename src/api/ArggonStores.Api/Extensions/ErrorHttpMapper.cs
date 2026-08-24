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

        return statusCode switch
        {
            StatusCodes.Status409Conflict => controller.Conflict(message),
            StatusCodes.Status404NotFound => controller.NotFound(),
            StatusCodes.Status400BadRequest => controller.BadRequest(message),
            _ => controller.StatusCode(statusCode, message)
        };
    }
}
