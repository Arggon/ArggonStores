using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using System.Text;

namespace ArggonStores.Web.Tests.Services;

public class AuthStateGetRefreshDelayTest
{
    [Fact]
    public void GetRefreshDelay_ValidTokenWithFutureExp_ReturnsProportionalDelay()
    {
        var remaining = TimeSpan.FromHours(1);
        var exp = DateTimeOffset.UtcNow.Add(remaining).ToUnixTimeSeconds();
        var sut = CreateAuthState(BuildToken(exp));

        var delay = sut.GetRefreshDelay();

        Assert.True(delay > TimeSpan.Zero, "Delay should be positive for a future exp.");
        var expected = remaining * 0.75;
        Assert.InRange(delay.TotalSeconds, expected.TotalSeconds - 10, expected.TotalSeconds + 10);
    }

    [Fact]
    public void GetRefreshDelay_MalformedToken_ReturnsSixHoursAndDoesNotThrow()
    {
        var sut = CreateAuthState("not-a-jwt");

        var delay = sut.GetRefreshDelay();

        Assert.Equal(TimeSpan.FromHours(6), delay);
    }

    [Fact]
    public void GetRefreshDelay_MissingExpClaim_ReturnsSixHoursAndDoesNotThrow()
    {
        var sut = CreateAuthState(BuildToken(null));

        var delay = sut.GetRefreshDelay();

        Assert.Equal(TimeSpan.FromHours(6), delay);
    }

    [Fact]
    public void GetRefreshDelay_NullAccessToken_ReturnsSixHours()
    {
        var sut = CreateAuthState(null);

        var delay = sut.GetRefreshDelay();

        Assert.Equal(TimeSpan.FromHours(6), delay);
    }

    private static AuthState CreateAuthState(string? accessToken)
    {
        var auth = new AuthState(
            new ArggonStores.Web.Services.LocalStorage(Mock.Of<IJSRuntime>()),
            new HttpClient(),
            Mock.Of<ITokenManager>(),
            Mock.Of<IBroadcastChannelService>(),
            Mock.Of<NavigationManager>(),
            Mock.Of<IQueryCacheService>(),
            NullLogger<AuthState>.Instance);
        ((IAuthStateTokenMutator)auth).SetTokens(accessToken, null);
        return auth;
    }

    private static string BuildToken(long? expUnixSeconds)
    {
        var header = Base64UrlEncode("{\"alg\":\"none\",\"typ\":\"JWT\"}");
        var payload = expUnixSeconds.HasValue
            ? Base64UrlEncode($"{{\"exp\":{expUnixSeconds.Value}}}")
            : Base64UrlEncode("{}");
        return $"{header}.{payload}.signature";
    }

    private static string Base64UrlEncode(string value) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(value))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
