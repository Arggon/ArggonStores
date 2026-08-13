namespace ArggonStores.Application.Auth;

public interface ITokenGenerator
{
    string GenerateAccessToken(Guid userId, string username, string role);
}
