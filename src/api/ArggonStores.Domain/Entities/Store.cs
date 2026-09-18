using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

public class Store
{
    public Store()
    {
    }

    public Store(
        Guid id,
        string name,
        string address,
        string? phone,
        string? email,
        string? hours,
        string? logoUrl,
        double? latitude,
        double? longitude,
        string subdomain,
        DateTime createdAt)
    {
        Id = id;
        Name = name;
        Address = address;
        Phone = phone;
        Email = email;
        Hours = hours;
        LogoUrl = logoUrl;
        Latitude = latitude;
        Longitude = longitude;
        Subdomain = subdomain;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
        IsActive = true;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? Hours { get; private set; }
    public string? LogoUrl { get; private set; }
    public string? FooterMessage { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public string Subdomain { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public void UpdateDetails(string name, string address, string subdomain)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainValidationException("Store name is required.");
        }

        if (string.IsNullOrWhiteSpace(address))
        {
            throw new DomainValidationException("Store address is required.");
        }

        if (string.IsNullOrWhiteSpace(subdomain))
        {
            throw new DomainValidationException("Store subdomain is required.");
        }

        Name = name;
        Address = address;
        Subdomain = subdomain;
    }

    public void Update(
        string? name,
        string? address,
        string? phone,
        string? email,
        string? hours,
        string? logoUrl,
        double? latitude,
        double? longitude,
        string? subdomain,
        string? footerMessage = null)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            Name = name;
        }

        if (!string.IsNullOrWhiteSpace(address))
        {
            Address = address;
        }

        if (phone is not null)
        {
            Phone = phone;
        }

        if (email is not null)
        {
            Email = email;
        }

        if (hours is not null)
        {
            Hours = hours;
        }

        if (logoUrl is not null)
        {
            LogoUrl = logoUrl;
        }

        if (latitude.HasValue)
        {
            Latitude = latitude;
        }

        if (longitude.HasValue)
        {
            Longitude = longitude;
        }

        if (!string.IsNullOrWhiteSpace(subdomain))
        {
            Subdomain = subdomain;
        }

        if (footerMessage is not null)
        {
            if (footerMessage.Length > 500)
            {
                throw new DomainValidationException("Store footer message must be at most 500 characters long.");
            }

            FooterMessage = footerMessage;
        }

        UpdatedAt = DateTime.UtcNow;
    }

    public void Deactivate()
    {
        IsActive = false;
        UpdatedAt = DateTime.UtcNow;
    }
}
