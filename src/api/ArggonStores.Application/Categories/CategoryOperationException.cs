using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Inventory;

namespace ArggonStores.Application.Categories;










public sealed class CategoryOperationException : DomainValidationException
{
    public CategoryOperationException(string errorCode, string message) : base(message)
    {
        ErrorCode = errorCode;
    }


    public string ErrorCode { get; }
}
