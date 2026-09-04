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

/// <summary>Registration request for a customer (shopper) account.</summary>
public record CustomerRegisterRequest
{
    /// <summary>Customer email address (unique platform-wide, case-insensitive).</summary>
    public string Email { get; init; } = string.Empty;
    /// <summary>Plain-text password; hashed before storage.</summary>
    public string Password { get; init; } = string.Empty;
    /// <summary>Customer full name.</summary>
    public string FullName { get; init; } = string.Empty;
    /// <summary>Optional phone number.</summary>
    public string? Phone { get; init; }
}

/// <summary>Login credentials for a customer (shopper) account.</summary>
public record CustomerLoginRequest
{
    /// <summary>Customer email address.</summary>
    public string Email { get; init; } = string.Empty;
    /// <summary>Plain-text password.</summary>
    public string Password { get; init; } = string.Empty;
}

/// <summary>Authenticated customer information.</summary>
public record CustomerDto
{
    public Guid Id { get; init; }
    public string Email { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string? Phone { get; init; }
}

/// <summary>Tokens and profile returned after customer registration or login.</summary>
/// <remarks>
/// The refresh token deliberately does NOT appear here: it travels only in the HttpOnly
/// session cookie (design D4). The raw token reaches the controller through
/// <c>CustomerAuthResult</c> in the Application layer, never through this wire DTO.
/// </remarks>
public record CustomerAuthResponse
{
    /// <summary>Short-lived JWT access token with the customer subject type.</summary>
    public string AccessToken { get; init; } = string.Empty;
    public required CustomerDto Customer { get; init; }
}

/// <summary>Editable customer profile data.</summary>
public record CustomerProfileUpdateRequest
{
    public string FullName { get; init; } = string.Empty;
    public string? Phone { get; init; }
}

/// <summary>
/// Authenticated password change: verifies the current password, then sets the new one.
/// Other sessions (refresh families) are signed out; the current session stays alive.
/// </summary>
public record CustomerChangePasswordRequest
{
    /// <summary>The customer's current password (verified before the change).</summary>
    public string CurrentPassword { get; init; } = string.Empty;
    /// <summary>The replacement password (strength rules as on registration).</summary>
    public string NewPassword { get; init; } = string.Empty;
}

/// <summary>Password reset request (email only; response is identical whether or not the account exists).</summary>
public record CustomerPasswordResetRequestRequest
{
    public string Email { get; init; } = string.Empty;
}

/// <summary>Password reset confirmation with the single-use token and the new password.</summary>
public record CustomerPasswordResetConfirmRequest
{
    public string Email { get; init; } = string.Empty;
    public string Token { get; init; } = string.Empty;
    public string NewPassword { get; init; } = string.Empty;
}

/// <summary>
/// Customer refresh request. The refresh token normally travels in the HttpOnly session
/// cookie; the body field is a fallback for non-cookie clients (and is ignored when the
/// cookie is present).
/// </summary>
public record CustomerRefreshRequest
{
    public string? RefreshToken { get; init; }
}

/// <summary>Short-lived access token (and profile) returned by the customer refresh endpoint.</summary>
public record CustomerRefreshResponse
{
    public string AccessToken { get; init; } = string.Empty;
    public required CustomerDto Customer { get; init; }
}

/// <summary>Generic informational response (identical for known and unknown emails on reset requests).</summary>
public record CustomerMessageResponse
{
    public string Message { get; init; } = string.Empty;
}

/// <summary>Antiforgery token issued for the WASM client (sent back on mutations via the header).</summary>
public record AntiforgeryTokenResponse
{
    public string Token { get; init; } = string.Empty;
    public string HeaderName { get; init; } = string.Empty;
}
