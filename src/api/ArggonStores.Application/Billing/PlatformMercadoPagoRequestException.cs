namespace ArggonStores.Application.Billing;

/// <summary>
/// Platform MP rejected a preapproval create with a non-transient client/API error (typically HTTP 4xx).
/// Kept in Billing (not Application.Payments) so T-arch-1 stays clean.
/// </summary>
public sealed class PlatformMercadoPagoRequestException : Exception
{
    public PlatformMercadoPagoRequestException(string message, int? statusCode = null, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
    }

    public int? StatusCode { get; }
}

/// <summary>
/// Platform MP upstream fault (5xx or 429). Handler maps to 502; webhook IsTransient still uses
/// <c>MercadoPagoServerException</c> on the shopper payment path (#1086).
/// </summary>
public sealed class PlatformMercadoPagoUpstreamException : Exception
{
    public PlatformMercadoPagoUpstreamException(
        string message,
        int? statusCode = null,
        bool rateLimited = false,
        Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
        RateLimited = rateLimited;
    }

    public int? StatusCode { get; }
    public bool RateLimited { get; }
}
