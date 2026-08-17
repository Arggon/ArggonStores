namespace ArggonStores.Domain.Configuration;

public class JwtSettings
{
    public string Secret { get; set; } = string.Empty;
    public string Issuer { get; set; } = "ArggonStores";
    public string Audience { get; set; } = "ArggonStores";
    public int ExpiryHours { get; set; } = 8;
    public int RefreshTokenExpiryDays { get; set; } = 7;
}
