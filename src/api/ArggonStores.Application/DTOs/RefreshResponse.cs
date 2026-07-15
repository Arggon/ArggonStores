namespace ArggonStores.Application.DTOs;

public class RefreshResponse
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public required UserDto User { get; set; }
}
