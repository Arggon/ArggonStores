using ArggonStores.Domain.Abstractions;

namespace ArggonStores.Application.Auth;

public class AuthService : IAuthService
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenGenerator _tokenGenerator;
    private readonly IRefreshTokenService _refreshTokenService;
    private readonly IStoreActivityChecker _storeActivityChecker;

    public AuthService(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        ITokenGenerator tokenGenerator,
        IRefreshTokenService refreshTokenService,
        IStoreActivityChecker storeActivityChecker)
    {
        _storeActivityChecker = storeActivityChecker;
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _tokenGenerator = tokenGenerator;
        _refreshTokenService = refreshTokenService;
    }

    public async Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByUsernameAsync(request.Username, cancellationToken);

        if (user == null || !user.IsActive)
            return null;

        if (!_passwordHasher.Verify(request.Password, user.PasswordHash))
            return null;

        // #928: staff of a deactivated store get the same generic failure as bad
        // credentials (checked after the password so it can't be used to enumerate).
        if (user.StoreId is { } storeId && !await _storeActivityChecker.IsActiveAsync(storeId, cancellationToken))
            return null;

        var accessToken = _tokenGenerator.GenerateAccessToken(user.Id, user.Username, user.Role.ToString(), user.StoreId, user.FullName);

        var issuedRefreshToken = await _refreshTokenService.IssueRefreshTokenAsync(user.Id, null, cancellationToken);

        return new LoginResponse
        {
            AccessToken = accessToken,
            RefreshToken = issuedRefreshToken.RawToken,
            User = new UserDto
            {
                Id = user.Id,
                StoreId = user.StoreId,
                Username = user.Username,
                FullName = user.FullName,
                Role = user.Role.ToString()
            }
        };
    }

    public string GenerateAccessToken(Guid userId, string username, string role, Guid? storeId, string? fullName)
    {
        return _tokenGenerator.GenerateAccessToken(userId, username, role, storeId, fullName);
    }
}
