using ArggonStores.Shared.Auth;

namespace ArggonStores.Web.Services.Abstractions;









public interface ICustomerSessionState
{

    bool IsAuthenticated { get; }


    CustomerDto? Customer { get; }





    string? AccessToken { get; }


    event Action? OnChange;







    CustomerSessionRestoreStatus RestoreStatus { get; }






    string? RestoreError { get; }











    Task InitializeAsync();









    Task RetryRestoreAsync();









    Task<string?> GetAntiforgeryTokenAsync(CancellationToken ct = default);






    void ApplySignIn(string accessToken, CustomerDto customer);


    void UpdateCustomer(CustomerDto customer);



















    Task<bool> TrySilentRefreshAsync(CancellationToken ct = default);










    bool IsRefreshFailureRecoverable { get; }










    Task LogoutAsync(CancellationToken ct = default);









    void SignOut();
}
