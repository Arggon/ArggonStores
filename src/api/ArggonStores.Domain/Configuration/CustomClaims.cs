namespace ArggonStores.Domain.Configuration;

/// <summary>
/// Claim names and values issued by <c>JwtTokenGenerator</c> (Infrastructure.Auth) and
/// read by the API controllers. Single source of truth so issuer and readers cannot
/// drift apart.
/// </summary>
public static class CustomClaims
{
    /// <summary>Guid of the subject: staff user id or customer id depending on <see cref="SubjectType"/>.</summary>
    public const string UserId = "UserId";

    /// <summary>Discriminator between token audiences: "customer" for shopper tokens, absent for staff tokens.</summary>
    public const string SubjectType = "SubjectType";

    /// <summary><see cref="SubjectType"/> value carried by customer (shopper) access tokens.</summary>
    public const string CustomerSubjectType = "customer";
}
