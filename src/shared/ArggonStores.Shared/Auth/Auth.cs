namespace ArggonStores.Shared.Auth;

/// <summary>Authentication credentials for user login.</summary>
public record LoginRequest
{
    /// <summary>Store username.</summary>
    public string Username { get; init; } = string.Empty;
    /// <summary>Account password.</summary>
    public string Password { get; init; } = string.Empty;
}

/// <summary>Authenticated user information returned after login.</summary>
public record UserDto
{
    /// <summary>Unique identifier for the user.</summary>
    public Guid Id { get; init; }
    /// <summary>Identifier of the store the user belongs to, if any.</summary>
    public Guid? StoreId { get; init; }
    /// <summary>Username used for authentication.</summary>
    public string Username { get; init; } = string.Empty;
    /// <summary>Full display name of the user.</summary>
    public string FullName { get; init; } = string.Empty;
    /// <summary>Role assigned to the user (e.g. Admin, Cashier).</summary>
    public string Role { get; init; } = string.Empty;
}

/// <summary>Response returned after a successful login containing tokens and user data.</summary>
public record LoginResponse
{
    /// <summary>JWT access token for API authorization.</summary>
    public string AccessToken { get; init; } = string.Empty;
    /// <summary>Refresh token for obtaining a new access token.</summary>
    public string RefreshToken { get; init; } = string.Empty;
    /// <summary>Authenticated user details.</summary>
    public required UserDto User { get; init; }
}

/// <summary>Response returned after a successful token refresh.</summary>
public record RefreshResponse
{
    /// <summary>New JWT access token.</summary>
    public string AccessToken { get; init; } = string.Empty;
    /// <summary>New refresh token.</summary>
    public string RefreshToken { get; init; } = string.Empty;
    /// <summary>User details associated with the refreshed session.</summary>
    public required UserDto User { get; init; }
}
