namespace ArggonStores.Api.Auth.PlatformAdmin;








public static class PlatformAdminAuthDefaults
{

    public const string AuthenticationScheme = "PlatformAdmin";


    public const string PolicyName = "PlatformAdmin";


    public const string RequireRecentStepUpPolicyName = "RequireRecentStepUp";


    public const string ConfigSection = "PlatformAdmin";


    public const string RoutePrefix = "/api/platform-admin";


    public const string GroupsClaimType = "groups";


    public const string ObjectIdClaimType = "oid";


    public const string ObjectIdClaimTypeMapped = "http://schemas.microsoft.com/identity/claims/objectidentifier";



    public const string TenantIdClaimType = "tid";


    public const string TenantIdClaimTypeMapped = "http://schemas.microsoft.com/identity/claims/tenantid";


    public const string AuthTimeClaimType = "auth_time";


    public const string AmrClaimType = "amr";





    public const string AmrClaimTypeMapped = "http://schemas.microsoft.com/claims/authnmethodsreferences";


    public const string AcrsClaimType = "acrs";





    public static readonly string[] AcceptedMfaAmrValues = ["mfa", "fido", "ngcmfa"];


    public const string PlaceholderAuthenticationContext = "acr:platformadmin-stepup";






    public const string TestingHmacKey = "ArggonStores_PlatformAdmin_TestSigningKey_256bit_Min!";


    public static readonly string[] GroupsOverageClaimTypes =
    [
        "_claim_names",
        "_claim_sources",
        "hasgroups",
    ];
}
