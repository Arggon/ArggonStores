using System.Text.RegularExpressions;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.ValueObjects;

public sealed record Phone
{
    private static readonly Regex PhonePattern = new(
        @"^(?=.*\d)[+0-9 ()-]{7,20}$",
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(1));

    public string Value { get; }

    public Phone(string value)
    {
        if (string.IsNullOrEmpty(value) || !PhonePattern.IsMatch(value))
        {
            throw new DomainValidationException("Phone is not a valid phone number.");
        }

        Value = value;
    }
}
