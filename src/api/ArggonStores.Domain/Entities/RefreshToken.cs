namespace ArggonStores.Domain.Entities;

using ArggonStores.Domain.Enums;

public class RefreshToken
{
    public Guid Id { get; set; }
    public Guid? UserId { get; set; }
    public User? User { get; set; }
    public Guid? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedByTokenHash { get; set; }
    public string? DeviceFingerprint { get; set; }
    public RefreshTokenSubjectType SubjectType { get; set; } = RefreshTokenSubjectType.Staff;
}
