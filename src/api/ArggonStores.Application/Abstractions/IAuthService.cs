using ArggonStores.Application.DTOs;

namespace ArggonStores.Application.Abstractions;

public interface IAuthService
{
    Task<LoginResponse?> LoginAsync(LoginRequest request);
}
