using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Inventory;

namespace ArggonStores.Application.Categories;

/// <summary>
/// Expected, client-visible category-management failure: a duplicate sibling name, a
/// missing parent, an empty name, or a delete blocked by products/subcategories.
/// Carries the stable <see cref="CategoryErrorCodes"/> identifier so the controller
/// maps the status code and the Blazor manager renders its copy from the structured
/// signal — never from the human-readable message (spec result-error-handling-092).
/// A <see cref="DomainValidationException"/> so the category rules stay recognizable
/// as domain-level validation, following <c>InsufficientStockException</c>.
/// </summary>
public sealed class CategoryOperationException : DomainValidationException
{
    public CategoryOperationException(string errorCode, string message) : base(message)
    {
        ErrorCode = errorCode;
    }

    /// <summary>One of the <see cref="CategoryErrorCodes"/> constants.</summary>
    public string ErrorCode { get; }
}
