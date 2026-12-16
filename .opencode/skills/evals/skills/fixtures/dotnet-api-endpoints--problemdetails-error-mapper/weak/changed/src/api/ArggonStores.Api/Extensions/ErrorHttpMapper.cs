return statusCode switch {
  StatusCodes.Status409Conflict => controller.Conflict(message),
  StatusCodes.Status400BadRequest => controller.BadRequest(message),
  _ => controller.StatusCode(statusCode, message)
};
var json = JsonSerializer.Serialize(new { error = "Internal Server Error", statusCode = 500 });
