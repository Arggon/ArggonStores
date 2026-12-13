using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

public class Customer
{
    public Customer()
    {
    }

    public Customer(
        Guid id,
        string email,
        string passwordHash,
        string fullName,
        string? phone = null,
        bool isActive = true,
        DateTime? lockoutEnd = null,
        int failedAccessCount = 0,
        DateTime? createdAt = null)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new DomainValidationException("Email is required.");
        }

        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainValidationException("Password hash is required.");
        }

        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainValidationException("Full name is required.");
        }

        Id = id;
        Email = email.Trim().ToLowerInvariant();
        PasswordHash = passwordHash;
        FullName = fullName;
        Phone = phone;
        IsActive = isActive;
        LockoutEnd = lockoutEnd;
        FailedAccessCount = failedAccessCount;
        CreatedAt = createdAt ?? DateTime.UtcNow;
    }

    public Guid Id { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime? LockoutEnd { get; private set; }
    public int FailedAccessCount { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public string? PasswordResetTokenHash { get; private set; }
    public DateTime? PasswordResetTokenExpiresAt { get; private set; }

    public ICollection<CustomerAddress> Addresses { get; set; } = [];

    public bool IsLockedOut(DateTime utcNow)
    {
        return LockoutEnd.HasValue && LockoutEnd.Value > utcNow;
    }

    public void RecordFailedAccess(DateTime utcNow, int maxFailedAccessCount, TimeSpan lockoutDuration)
    {
        if (maxFailedAccessCount < 1)
        {
            throw new DomainValidationException("Max failed access count must be at least 1.");
        }

        FailedAccessCount++;

        if (FailedAccessCount >= maxFailedAccessCount)
        {
            LockoutEnd = utcNow.Add(lockoutDuration);
            FailedAccessCount = 0;
        }
    }

    public void RecordSuccessfulLogin()
    {
        FailedAccessCount = 0;
        LockoutEnd = null;
    }

    public void SetPassword(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainValidationException("Password hash is required.");
        }

        PasswordHash = passwordHash;
        ClearPasswordResetToken();
    }

    public void ClearPasswordResetToken()
    {
        PasswordResetTokenHash = null;
        PasswordResetTokenExpiresAt = null;
    }

    public void UpdateProfile(string fullName, string? phone)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainValidationException("Full name is required.");
        }

        FullName = fullName.Trim();
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
    }

    public void Anonymize()
    {
        Email = $"deleted-{Id:N}@deleted.arggonstores.invalid";
        FullName = "Cuenta eliminada";
        Phone = null;
        PasswordHash = $"!anonymized-{Guid.NewGuid():N}";
        IsActive = false;
        LockoutEnd = null;
        FailedAccessCount = 0;
        PasswordResetTokenHash = null;
        PasswordResetTokenExpiresAt = null;
    }

}
