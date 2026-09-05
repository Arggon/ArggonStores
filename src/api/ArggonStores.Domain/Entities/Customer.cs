using System.Security.Cryptography;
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

    public void SetPasswordResetToken(string tokenHash, DateTime expiresAt, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(tokenHash))
        {
            throw new DomainValidationException("Password reset token hash is required.");
        }

        if (expiresAt <= utcNow)
        {
            throw new DomainValidationException("Password reset token expiry must be in the future.");
        }

        PasswordResetTokenHash = tokenHash;
        PasswordResetTokenExpiresAt = expiresAt;
    }

    public void ClearPasswordResetToken()
    {
        PasswordResetTokenHash = null;
        PasswordResetTokenExpiresAt = null;
    }

    public bool IsPasswordResetTokenValid(string tokenHash, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(PasswordResetTokenHash)
            || string.IsNullOrWhiteSpace(tokenHash)
            || PasswordResetTokenExpiresAt is not { } expiresAt
            || expiresAt <= utcNow)
        {
            return false;
        }

        return FixedTimeHexEquals(PasswordResetTokenHash, tokenHash);
    }

    /// <summary>
    /// Constant-time comparison of two hex-encoded hashes: both are decoded to bytes and
    /// compared with <see cref="CryptographicOperations.FixedTimeEquals"/> so the
    /// comparison does not leak matching-prefix information. Any decode or length
    /// mismatch simply means "invalid".
    /// </summary>
    private static bool FixedTimeHexEquals(string left, string right)
    {
        if (left.Length != right.Length)
            return false;

        try
        {
            return CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(left),
                Convert.FromHexString(right));
        }
        catch (FormatException)
        {
            return false;
        }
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

    // NOTE: the address-book invariants (one default address, first address forced
    // default) are owned by CustomerAccountService in the Application layer, not by
    // this aggregate: the unique filtered index on the default address forces a
    // two-phase save (clear the old default, persist, then write the new one) that
    // cannot be expressed as a single atomic aggregate mutation.
}
