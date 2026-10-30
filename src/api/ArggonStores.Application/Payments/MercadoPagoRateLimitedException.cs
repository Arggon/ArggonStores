namespace ArggonStores.Application.Payments;

/// <summary>Mercado Pago returned HTTP 429 (or asked us to back off via Retry-After).</summary>
public sealed class MercadoPagoRateLimitedException : Exception
{
    public MercadoPagoRateLimitedException(string message, TimeSpan? retryAfter = null, int? statusCode = null)
        : base(message)
    {
        RetryAfter = retryAfter;
        StatusCode = statusCode;
    }

    public TimeSpan? RetryAfter { get; }
    public int? StatusCode { get; }
}
