using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ArggonStores.Application.Auth;
using ArggonStores.Domain.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Infrastructure.Auth;

public class JwtTokenGenerator : ITokenGenerator
{
    private readonly JwtSettings _jwtSettings;

    public JwtTokenGenerator(JwtSettings jwtSettings)
    {
        _jwtSettings = jwtSettings;
    }

    public string GenerateAccessToken(Guid userId, string username, string role, Guid? storeId, string? fullName)
    {
        var claims = new List<Claim>
        {
            new(CustomClaims.UserId, userId.ToString()),
            new("Username", username),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, username),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (storeId.HasValue)
            claims.Add(new Claim("StoreId", storeId.Value.ToString()));

        if (fullName is not null)
            claims.Add(new Claim("FullName", fullName));

        return BuildToken(claims);
    }

    public string GenerateCustomerAccessToken(Guid customerId, string email, string fullName)
    {
        var claims = new List<Claim>
        {
            new(CustomClaims.UserId, customerId.ToString()),
            new("Username", email),
            new(CustomClaims.SubjectType, CustomClaims.CustomerSubjectType),
            new(JwtRegisteredClaimNames.Sub, email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (!string.IsNullOrEmpty(fullName))
            claims.Add(new Claim("FullName", fullName));

        return BuildToken(claims);
    }

    private string BuildToken(IEnumerable<Claim> claims)
    {
        var secret = _jwtSettings.Secret
            ?? throw new InvalidOperationException("Jwt:Secret is not configured.");

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _jwtSettings.Issuer,
            audience: _jwtSettings.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(_jwtSettings.ExpiryHours),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
