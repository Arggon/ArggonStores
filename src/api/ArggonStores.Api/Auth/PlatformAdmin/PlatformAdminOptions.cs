namespace ArggonStores.Api.Auth.PlatformAdmin;







public sealed class PlatformAdminOptions
{

    public bool Enabled { get; set; }


    public string TenantId { get; set; } = "";






    public string Authority { get; set; } = "";


    public string Audience { get; set; } = "";





    public string GroupId { get; set; } = "";




    public string[] ForbiddenAudiences { get; set; } = ["ArggonStores"];





    public string[] ForbiddenAuthorizedParties { get; set; } = [];






    public string AuthenticationContext { get; set; } = PlatformAdminAuthDefaults.PlaceholderAuthenticationContext;


    public int AuthFailureLimit { get; set; } = 10;


    public int AuthFailureWindowMinutes { get; set; } = 15;


    public int AuthLockoutMinutes { get; set; } = 15;



    public static readonly TimeSpan MaxAccessTokenLifetime = TimeSpan.FromMinutes(15);


    public static readonly TimeSpan MaxStepUpAge = TimeSpan.FromMinutes(15);


    public static readonly TimeSpan AccessTokenClockSkew = TimeSpan.FromSeconds(30);




    public string ResolveAuthority()
    {
        if (!string.IsNullOrWhiteSpace(Authority))
            return Authority.Trim().TrimEnd('/');

        if (string.IsNullOrWhiteSpace(TenantId))
            return "";

        return $"https://login.microsoftonline.com/{TenantId.Trim()}/v2.0";
    }


    public string ResolveIssuer() => ResolveAuthority();
}
