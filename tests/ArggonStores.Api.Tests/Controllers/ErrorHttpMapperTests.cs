using ArggonStores.Api.Extensions;
using ArggonStores.Shared.Cart;
using ErrorOr;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Tests.Controllers;

public class ErrorHttpMapperTests
{
    private sealed class TestController : ControllerBase
    {
    }

    private static TestController CreateController()
    {
        return new TestController
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    [Fact]
    public void Map_ConflictError_Returns409WithDescription()
    {
        var error = Error.Conflict(description: "The cart was modified by another operation. Please try again.");

        var (statusCode, message) = ErrorHttpMapper.Map(error);

        Assert.Equal(StatusCodes.Status409Conflict, statusCode);
        Assert.Equal("The cart was modified by another operation. Please try again.", message);
    }

    [Fact]
    public void Map_NotFoundError_Returns404WithoutBody()
    {
        var error = Error.NotFound(description: "Cart not found.");

        var (statusCode, message) = ErrorHttpMapper.Map(error);

        Assert.Equal(StatusCodes.Status404NotFound, statusCode);
        Assert.Equal(string.Empty, message);
    }

    [Fact]
    public void Map_ValidationError_Returns400WithDescription()
    {
        var error = Error.Validation(description: "Quantity must be greater than zero.");

        var (statusCode, message) = ErrorHttpMapper.Map(error);

        Assert.Equal(StatusCodes.Status400BadRequest, statusCode);
        Assert.Equal("Quantity must be greater than zero.", message);
    }

    [Fact]
    public void Map_FailureError_DefaultsTo500WithDescription()
    {
        var error = Error.Failure(description: "Something went wrong.");

        var (statusCode, message) = ErrorHttpMapper.Map(error);

        Assert.Equal(StatusCodes.Status500InternalServerError, statusCode);
        Assert.Equal("Something went wrong.", message);
    }

    [Fact]
    public void ToActionResult_ConflictError_ReturnsConflictObjectResultWithMessage()
    {
        var controller = CreateController();
        var error = Error.Conflict(description: "The cart was modified by another operation. Please try again.");

        var actionResult = controller.ToActionResult(error);

        var conflictResult = Assert.IsType<ConflictObjectResult>(actionResult);
        Assert.Equal("The cart was modified by another operation. Please try again.", conflictResult.Value);
    }

    [Fact]
    public void ToActionResult_NotFoundError_ReturnsEmptyNotFoundResult()
    {
        var controller = CreateController();
        var error = Error.NotFound(description: "Cart not found.");

        var actionResult = controller.ToActionResult(error);

        Assert.IsType<NotFoundResult>(actionResult);
    }

    [Fact]
    public void ToActionResult_ValidationError_ReturnsBadRequestObjectResultWithMessage()
    {
        var controller = CreateController();
        var error = Error.Validation(description: "At least one item is required.");

        var actionResult = controller.ToActionResult(error);

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(actionResult);
        Assert.Equal("At least one item is required.", badRequestResult.Value);
    }

    [Fact]
    public void ToActionResult_CodedValidationError_ReturnsProblemDetailsWithExtensions()
    {
        var controller = CreateController();
        var error = Error.Validation(
            code: CartErrorCodes.InsufficientStock,
            description: "Insufficient stock for Milk.",
            metadata: new Dictionary<string, object>
            {
                [CartSyncErrorMetadata.ProductId] = Guid.NewGuid(),
                [CartSyncErrorMetadata.AvailableQuantity] = 5m,
                [CartSyncErrorMetadata.RequestedQuantity] = 6m
            });

        var actionResult = controller.ToActionResult(error);

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(actionResult);
        var problem = Assert.IsType<ProblemDetails>(badRequestResult.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
        Assert.Equal("Insufficient stock for Milk.", problem.Detail);
        Assert.Equal(CartErrorCodes.InsufficientStock, problem.Extensions[CartErrorCodes.CodeKey]);
        Assert.Equal(4, problem.Extensions.Count);
        Assert.Equal(5m, Assert.IsType<decimal>(problem.Extensions[CartSyncErrorMetadata.AvailableQuantity]));
        Assert.Equal(6m, problem.Extensions[CartSyncErrorMetadata.RequestedQuantity]);
        Assert.NotNull(problem.Extensions[CartSyncErrorMetadata.ProductId]);
    }

    [Fact]
    public void ToActionResult_UnexpectedError_Returns500StatusCodeResultWithMessage()
    {
        var controller = CreateController();
        var error = Error.Failure(description: "Something went wrong.");

        var actionResult = controller.ToActionResult(error);

        var statusCodeResult = Assert.IsType<ObjectResult>(actionResult);
        Assert.Equal(StatusCodes.Status500InternalServerError, statusCodeResult.StatusCode);
        Assert.Equal("Something went wrong.", statusCodeResult.Value);
    }
}
