using System.IdentityModel.Tokens.Jwt;
using ArggonStores.Shared.Auth;
using ArggonStores.Application.Auth;
using System.Security.Claims;
using System.Text;
using ArggonStores.Shared;
using ArggonStores.Domain.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Application.Auth;

public class AuthService : IAuthService
{
    private readonly IUserRepository _userRepository;
    private readonly IConfiguration _configuration;
    private readonly RefreshTokenService _refreshTokenService;

    public AuthService(
        IUserRepository userRepository,
        IConfiguration configuration,
        RefreshTokenService refreshTokenService)
    {
        _userRepository = userRepository;
        _configuration = configuration;
        _refreshTokenService = refreshTokenService;
    }

    public async Task<LoginResponse?> LoginAsync(LoginRequest request)
    {
        var user = await _userRepository.GetByUsernameAsync(request.Username);

        if (user == null || !user.IsActive)
            return null;

        if (!BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            return null;

        var accessToken = GenerateJwtToken(user.Id, user.Username, user.Role.ToString());

        var issuedRefreshToken = await _refreshTokenService.IssueRefreshTokenAsync(user.Id, null);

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

    public string GenerateAccessToken(Guid userId, string username, string role)
    {
        return GenerateJwtToken(userId, username, role);
    }

    private string GenerateJwtToken(Guid userId, string username, string role)
    {
        var secret = _configuration["Jwt:Secret"]
            ?? throw new InvalidOperationException("Jwt:Secret is not configured.");
        var issuer = _configuration["Jwt:Issuer"] ?? "ArggonStores";
        var audience = _configuration["Jwt:Audience"] ?? "ArggonStores";
        var expiryHours = int.TryParse(_configuration["Jwt:ExpiryHours"], out var h) ? h : 8;

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim("UserId", userId.ToString()),
            new Claim("Username", username),
            new Claim(ClaimTypes.Role, role),
            new Claim(JwtRegisteredClaimNames.Sub, username),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(expiryHours),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
