using ArggonStores.Shared.Auth;

namespace ArggonStores.Application.Auth;

/// <summary>
/// Result of a successful customer registration or login. Unlike the wire
/// <see cref="CustomerAuthResponse"/>, this carries the raw refresh token so the API
/// controller can set the HttpOnly session cookie — the token never serializes to the
/// HTTP response body (design D4).
/// </summary>
public record CustomerAuthResult
{
    public required string AccessToken { get; init; }
    public required string RawRefreshToken { get; init; }
    public required CustomerDto Customer { get; init; }
}
