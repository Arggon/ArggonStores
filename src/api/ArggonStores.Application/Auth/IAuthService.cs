
namespace ArggonStores.Application.Auth;

public interface IAuthService
{
    Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    string GenerateAccessToken(Guid userId, string username, string role, Guid? storeId, string? fullName);
}
