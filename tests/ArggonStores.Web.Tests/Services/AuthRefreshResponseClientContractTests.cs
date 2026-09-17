using System.Text.Json;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Serialization;
using Xunit;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Client-side wire contract for the <c>/api/auth/refresh</c> payload (routed
/// through <see cref="ClientJsonSerializerOptions.Default"/> in task
/// task-route-ad-hoc-jsonserializeroptions-through-shared-instances): the shared
/// client options must deserialize the exact camelCase body the API produces
/// (per <c>AddJsonOptions</c> in the API's <c>Program.cs</c>), replacing the
/// ad-hoc case-insensitive-only options the boot-time silent refresh used.
/// </summary>
public class AuthRefreshResponseClientContractTests
{
    [Fact]
    public void ApiShapedCamelCaseRefreshPayload_Deserializes_ViaSharedClientOptions()
    {
        // Exact shape the API produces with its real options: camelCase keys,
        // nested user DTO included.
        const string json = """
            {"accessToken":"access.jwt.token","refreshToken":"refresh-token","user":{"id":"0198c2e7-6f2a-7c1e-b3d4-5f6a7b8c9d0e","storeId":"0198c2e7-6f2a-7c1e-b3d4-5f6a7b8c9d0f","username":"admin","fullName":"Store Admin","role":"Manager"}}
            """;

        var refreshResponse = JsonSerializer.Deserialize<RefreshResponse>(json, ClientJsonSerializerOptions.Default);

        Assert.NotNull(refreshResponse);
        Assert.Equal("access.jwt.token", refreshResponse!.AccessToken);
        Assert.Equal("refresh-token", refreshResponse.RefreshToken);
        Assert.Equal("admin", refreshResponse.User.Username);
        Assert.Equal("Manager", refreshResponse.User.Role);
        Assert.Equal(Guid.Parse("0198c2e7-6f2a-7c1e-b3d4-5f6a7b8c9d0f"), refreshResponse.User.StoreId);
    }
}
