using ArggonStores.Application.DTOs;

namespace ArggonStores.Application.Abstractions;

public interface IAuthService
{
    Task<LoginResponse?> LoginAsync(LoginRequest request);
    string GenerateAccessToken(Guid userId, string username, string role);
}
