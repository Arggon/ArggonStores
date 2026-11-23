namespace ArggonStores.Api.Auth;







public class CustomerSessionCookieOptions
{
    public const string SectionName = "Authentication:CustomerCookie";


    public string CookieName { get; set; } = "arggonstores.customer.refresh";






    public string? ParentDomain { get; set; }


    public bool HttpOnly { get; set; } = true;


    public bool Secure { get; set; } = true;


    public SameSiteMode SameSite { get; set; } = SameSiteMode.Lax;





    public const string CookiePath = "/api/account";
}
