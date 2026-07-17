namespace ArggonStores.Web.Models;

public class LoginRequest
{
    public required string Username { get; set; }
    public required string Password { get; set; }
}

public class User
{
    public required string Id { get; set; }
    public required string Username { get; set; }
    public required string FullName { get; set; }
    public required string Role { get; set; }
    public string? StoreId { get; set; }
}

public class LoginResponse
{
    public required string AccessToken { get; set; }
    public required string RefreshToken { get; set; }
    public required User User { get; set; }
}

public class RefreshResponse
{
    public required string AccessToken { get; set; }
    public required string RefreshToken { get; set; }
    public required User User { get; set; }
}
