using ArggonStores.Shared.Auth;

namespace ArggonStores.Application.Auth;







public record CustomerAuthResult
{
    public required string AccessToken { get; init; }
    public required string RawRefreshToken { get; init; }
    public required CustomerDto Customer { get; init; }
}
