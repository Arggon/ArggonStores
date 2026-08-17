using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.ValueObjects;

public sealed record Price
{
    public decimal Value { get; }

    public Price(decimal value)
    {
        if (value <= 0m)
        {
            throw new DomainValidationException("Price must be greater than zero.");
        }

        Value = value;
    }
}
