namespace ArggonStores.Domain.Configuration;









public class MercadoPagoApplicationSettings
{

    public string ClientId { get; set; } = string.Empty;


    public string ClientSecret { get; set; } = string.Empty;








    public string RedirectUri { get; set; } = string.Empty;






    public string AccessToken { get; set; } = string.Empty;







    public bool UseTestToken { get; set; }


    public string OAuthSuccessRedirectUri { get; set; } = "/inventory/store-settings";


    public string OAuthFailureRedirectUri { get; set; } = "/inventory/store-settings";
}
