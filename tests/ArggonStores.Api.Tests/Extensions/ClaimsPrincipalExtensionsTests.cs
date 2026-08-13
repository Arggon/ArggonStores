using System.Security.Claims;
using ArggonStores.Api.Extensions;

namespace ArggonStores.Tests.Extensions;

public class ClaimsPrincipalExtensionsTests
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Fact]
    public void GetStoreId_ClaimPresent_ReturnsGuid()
    {
        var user = CreatePrincipal(("StoreId", StoreId.ToString()));

        Assert.Equal(StoreId, user.GetStoreId());
    }

    [Fact]
    public void GetStoreId_ClaimAbsent_ReturnsNull()
    {
        var user = CreatePrincipal(("UserId", UserId.ToString()));

        Assert.Null(user.GetStoreId());
    }

    [Fact]
    public void GetStoreId_ClaimMalformed_ReturnsNull()
    {
        var user = CreatePrincipal(("StoreId", "not-a-guid"));

        Assert.Null(user.GetStoreId());
    }

    [Fact]
    public void GetUserId_ClaimPresent_ReturnsGuid()
    {
        var user = CreatePrincipal(("UserId", UserId.ToString()));

        Assert.Equal(UserId, user.GetUserId());
    }

    [Fact]
    public void GetUserId_ClaimAbsent_ReturnsNull()
    {
        var user = CreatePrincipal(("StoreId", StoreId.ToString()));

        Assert.Null(user.GetUserId());
    }

    [Fact]
    public void GetUserId_ClaimMalformed_ReturnsNull()
    {
        var user = CreatePrincipal(("UserId", "not-a-guid"));

        Assert.Null(user.GetUserId());
    }

    private static ClaimsPrincipal CreatePrincipal(params (string Type, string Value)[] claims)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(
            claims.Select(c => new Claim(c.Type, c.Value))));
    }
}
