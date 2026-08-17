using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.ValueObjects;

public sealed record Quantity
{
    public decimal Value { get; }

    public Quantity(decimal value)
    {
        if (value <= 0m)
        {
            throw new DomainValidationException("Quantity must be greater than zero.");
        }

        Value = value;
    }
}
