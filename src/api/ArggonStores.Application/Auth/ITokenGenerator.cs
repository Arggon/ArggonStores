namespace ArggonStores.Application.Auth;

public interface ITokenGenerator
{
    string GenerateAccessToken(Guid userId, string username, string role, Guid? storeId, string? fullName);

    /// <summary>Generates a short-lived access token for a customer subject (subject-type claim = "customer").</summary>
    string GenerateCustomerAccessToken(Guid customerId, string email, string fullName);
}
