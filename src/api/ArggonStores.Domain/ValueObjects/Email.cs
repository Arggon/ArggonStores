using System.Text.RegularExpressions;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.ValueObjects;

public sealed record Email
{
    private static readonly Regex EmailPattern = new(
        @"^[^@\s]+@[^@\s]+\.[^@\s]+$",
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(1));

    public string Value { get; }

    public Email(string value)
    {
        if (string.IsNullOrEmpty(value) || !EmailPattern.IsMatch(value))
        {
            throw new DomainValidationException("Email is not a valid email address.");
        }

        Value = value;
    }
}
