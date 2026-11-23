namespace ArggonStores.Web.Services.Abstractions;







internal interface IAuthStateTokenMutator
{

    void SetTokens(string? accessToken, string? refreshToken);
}
