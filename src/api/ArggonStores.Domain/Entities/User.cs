using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

public class User
{
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public Guid? StoreId { get; set; }
    public Store? Store { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}
