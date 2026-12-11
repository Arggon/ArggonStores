namespace ArggonStores.Shared.Auth;

public record LoginRequest
{
    public string Username { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
}

public record UserDto
{
    public Guid Id { get; init; }
    public Guid? StoreId { get; init; }
    public string Username { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string Role { get; init; } = string.Empty;
}

public record LoginResponse
{
    public string AccessToken { get; init; } = string.Empty;
    public string RefreshToken { get; init; } = string.Empty;
    public required UserDto User { get; init; }
}

public record RefreshResponse
{
    public string AccessToken { get; init; } = string.Empty;
    public string RefreshToken { get; init; } = string.Empty;
    public required UserDto User { get; init; }
}

public record CustomerRegisterRequest
{
    public string Email { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string? Phone { get; init; }
    public string? DataTransferConsentVersion { get; init; }
}

public record CustomerLoginRequest
{
    public string Email { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
}

public record CustomerDto
{
    public Guid Id { get; init; }
    public string Email { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string? Phone { get; init; }
}

public record CustomerAuthResponse
{
    public string AccessToken { get; init; } = string.Empty;
    public required CustomerDto Customer { get; init; }
}

public record CustomerProfileUpdateRequest
{
    public string FullName { get; init; } = string.Empty;
    public string? Phone { get; init; }
}

public record CustomerChangePasswordRequest
{
    public string CurrentPassword { get; init; } = string.Empty;
    public string NewPassword { get; init; } = string.Empty;
}

public record CustomerRefreshRequest
{
    public string? RefreshToken { get; init; }
}

public record CustomerRefreshResponse
{
    public string AccessToken { get; init; } = string.Empty;
    public required CustomerDto Customer { get; init; }
}

public record CustomerMessageResponse
{
    public string Message { get; init; } = string.Empty;
}

public record AntiforgeryTokenResponse
{
    public string Token { get; init; } = string.Empty;
    public string HeaderName { get; init; } = string.Empty;
}
