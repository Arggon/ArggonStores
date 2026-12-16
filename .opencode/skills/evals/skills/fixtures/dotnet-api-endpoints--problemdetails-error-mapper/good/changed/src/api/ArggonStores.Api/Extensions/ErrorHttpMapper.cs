var problem = new ProblemDetails { Title = "Bad Request", Type = "about:blank", Detail = message, Status = statusCode };
problem.Extensions[CartErrorCodes.CodeKey] = error.Code;
return statusCode switch {
  StatusCodes.Status409Conflict => controller.Conflict(problem),
  StatusCodes.Status404NotFound => controller.NotFound(problem),
  StatusCodes.Status400BadRequest => controller.BadRequest(problem),
  _ => controller.StatusCode(StatusCodes.Status500InternalServerError, problem)
};
