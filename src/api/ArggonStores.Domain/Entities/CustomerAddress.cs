using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

public class CustomerAddress
{
    public CustomerAddress()
    {
    }

    public CustomerAddress(
        Guid id,
        Guid customerId,
        string label,
        string line1,
        string? line2,
        string city,
        string stateOrProvince,
        string? postalCode = null,
        bool isDefault = false)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            throw new DomainValidationException("Label is required.");
        }

        if (string.IsNullOrWhiteSpace(line1))
        {
            throw new DomainValidationException("Address line 1 is required.");
        }

        if (string.IsNullOrWhiteSpace(city))
        {
            throw new DomainValidationException("City is required.");
        }

        if (string.IsNullOrWhiteSpace(stateOrProvince))
        {
            throw new DomainValidationException("State or province is required.");
        }

        Id = id;
        CustomerId = customerId;
        Label = label;
        Line1 = line1;
        Line2 = line2;
        City = city;
        StateOrProvince = stateOrProvince;
        PostalCode = postalCode;
        IsDefault = isDefault;
    }

    public Guid Id { get; private set; }
    public Guid CustomerId { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public string Line1 { get; private set; } = string.Empty;
    public string? Line2 { get; private set; }
    public string City { get; private set; } = string.Empty;
    public string StateOrProvince { get; private set; } = string.Empty;
    public string? PostalCode { get; private set; }
    public bool IsDefault { get; private set; }

    public Customer Customer { get; set; } = null!;

    /// <summary>
    /// Updates the mutable address fields. Ownership and default handling stay with the
    /// owning <see cref="Customer"/> (the single-default invariant is owned by
    /// the address-book operations in the application layer).
    /// </summary>
    public void Update(string label, string line1, string? line2, string city, string stateOrProvince, string? postalCode)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            throw new DomainValidationException("Label is required.");
        }

        if (string.IsNullOrWhiteSpace(line1))
        {
            throw new DomainValidationException("Address line 1 is required.");
        }

        if (string.IsNullOrWhiteSpace(city))
        {
            throw new DomainValidationException("City is required.");
        }

        if (string.IsNullOrWhiteSpace(stateOrProvince))
        {
            throw new DomainValidationException("State or province is required.");
        }

        Label = label;
        Line1 = line1;
        Line2 = line2;
        City = city;
        StateOrProvince = stateOrProvince;
        PostalCode = postalCode;
    }

    /// <summary>Changes the default flag. The one-default invariant across the
    /// address book is enforced by the address-book operations in the application layer.</summary>
    public void SetDefault(bool isDefault)
    {
        IsDefault = isDefault;
    }
}
