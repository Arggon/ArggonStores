namespace ArggonStores.Application.DTOs;

public class UserDto
{
    public Guid Id { get; set; }
    public Guid? StoreId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
}
