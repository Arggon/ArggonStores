using System.Security.Claims;

namespace ArggonStores.Api.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static Guid? GetStoreId(this ClaimsPrincipal user)
    {
        return TryParseGuidClaim(user, "StoreId");
    }

    public static Guid? GetUserId(this ClaimsPrincipal user)
    {
        return TryParseGuidClaim(user, "UserId");
    }

    private static Guid? TryParseGuidClaim(ClaimsPrincipal user, string claimType)
    {
        var value = user.FindFirstValue(claimType);
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
