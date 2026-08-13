using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.ValueObjects;

public sealed record TaxRate
{
    public decimal Value { get; }

    public TaxRate(decimal value)
    {
        if (value < 0m || value > 1m)
        {
            throw new DomainValidationException("TaxRate must be between 0 and 1.");
        }

        Value = value;
    }
}
