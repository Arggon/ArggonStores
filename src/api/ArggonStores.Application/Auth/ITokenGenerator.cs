namespace ArggonStores.Application.Auth;

public interface ITokenGenerator
{
    string GenerateAccessToken(Guid userId, string username, string role, Guid? storeId, string? fullName);


    string GenerateCustomerAccessToken(Guid customerId, string email, string fullName);
}
